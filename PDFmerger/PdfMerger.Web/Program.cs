using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.IIS;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Services;
using PdfSharp;

var builder = WebApplication.CreateBuilder(args);

var licenseKey = builder.Configuration["PdfSharp:LicenseKey"];
if (string.IsNullOrWhiteSpace(licenseKey)) PdfSharpLicense.SetAgplLicense();
else PdfSharpLicense.LoadLicense(licenseKey);

builder.Services.AddSingleton<IValidateOptions<PdfMergerOptions>, PdfMergerOptionsValidator>();
builder.Services.AddOptions<PdfMergerOptions>()
    .Bind(builder.Configuration.GetSection(PdfMergerOptions.SectionName))
    .ValidateOnStart();

builder.Services.AddOptions<FormOptions>().Configure<IOptions<PdfMergerOptions>>((form, options) =>
{
    form.MultipartBodyLengthLimit = options.Value.MultipartRequestLimitBytes;
    form.ValueCountLimit = (int)Math.Min((long)options.Value.MaximumFiles + 16, int.MaxValue);
});
builder.Services.AddOptions<KestrelServerOptions>().Configure<IOptions<PdfMergerOptions>>((server, options) =>
    server.Limits.MaxRequestBodySize = options.Value.MultipartRequestLimitBytes);
builder.Services.AddOptions<IISServerOptions>().Configure<IOptions<PdfMergerOptions>>((server, options) =>
    server.MaxRequestBodySize = options.Value.MultipartRequestLimitBytes);

builder.Services.AddSingleton<TemporaryFileService>();
builder.Services.AddHostedService<TemporaryFileCleanupService>();
builder.Services.AddSingleton<IPdfValidationService, PdfValidationService>();
builder.Services.AddSingleton<IPdfMergeService, PdfMergeService>();

builder.Services.AddRazorPages();

var app = builder.Build();

app.UseExceptionHandler(error => error.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = "The request could not be completed." });
}));
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.Run();



