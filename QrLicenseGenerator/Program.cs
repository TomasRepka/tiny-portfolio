using Microsoft.Extensions.DependencyInjection;
using QrLicenseGenerator.Modules.WirePayment.Services;
using QrLicenseGenerator.Services;

namespace QrLicenseGenerator;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        MainForm? mainForm = null;
        var services = new ServiceCollection();
        services.AddWindowsFormsBlazorWebView();
        services.AddSingleton<IQrImageService, QrImageService>();
        services.AddSingleton<IFileSaveService>(_ => new FileSaveService(() => mainForm));
        services.AddSingleton<IbanValidator>();
        services.AddSingleton<EpcQrPayloadBuilder>();
        services.AddSingleton<StructuredWirePayloadBuilder>();
        services.AddSingleton<IWirePaymentQrService, WirePaymentQrService>();

#if DEBUG
        services.AddBlazorWebViewDeveloperTools();
#endif

        using var serviceProvider = services.BuildServiceProvider();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        mainForm = new MainForm(serviceProvider);
        Application.Run(mainForm);
    }
}
