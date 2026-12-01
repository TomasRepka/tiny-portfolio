# QR License Generator

`QrLicenseGenerator` is a Windows-only Windows Forms Blazor Hybrid desktop utility that creates
high-resolution promotional QR images. The QR payload contains only the app
download URL. The platform and activation key are drawn separately as visible
caption text. The exported canvas is transparent, with independent black frames
around the white QR panel and the white caption label. Frame width, corner
radius, and frame colour can be adjusted from the design section.
When platform, activation key, and custom caption are all blank, the caption
label is omitted from the exported PNG.

## Prerequisites and project creation

Run these commands in Windows 11 PowerShell:

```powershell
dotnet --info
dotnet new winforms -n QrLicenseGenerator
Set-Location QrLicenseGenerator
dotnet add package Microsoft.AspNetCore.Components.WebView.WindowsForms --version 10.0.20
dotnet add package QRCoder
dotnet add package SkiaSharp
```

The generated project in this repository targets:

```text
net10.0-windows
```

The project intentionally does not use `UseMaui`, MAUI packages, or a MAUI
Windows workload. It uses Windows Forms plus
`Microsoft.AspNetCore.Components.WebView.WindowsForms`
to host Razor components as a native Windows application.

## Project structure

```text
QrLicenseGenerator
|-- Components
|   |-- Layout
|   |   `-- MainLayout.razor
|   |-- Pages
|   |   `-- Home.razor
|   `-- Routes.razor
|-- Models
|   |-- FileSaveResult.cs
|   |-- QrImageResult.cs
|   `-- QrLicenseRequest.cs
|-- Services
|   |-- FileSaveService.cs
|   |-- IFileSaveService.cs
|   |-- IQrImageService.cs
|   `-- QrImageService.cs
|-- wwwroot
|   |-- css
|   |   `-- app.css
|   `-- index.html
|-- MainForm.cs
|-- Program.cs
`-- QrLicenseGenerator.csproj
```

`MainForm.cs` hosts the Windows Forms `BlazorWebView` and mounts
`Components/Routes.razor`. Razor page discovery remains automatic.

## Wire payment QR module

The reusable module is under `Modules/WirePayment`:

```text
Modules/WirePayment
|-- Components
|   `-- WirePaymentQr.razor
|-- Models
|   |-- WirePaymentRequest.cs
|   |-- WireQrFormat.cs
|   `-- WireQrResult.cs
`-- Services
    |-- EpcQrPayloadBuilder.cs
    |-- IbanValidator.cs
    |-- IWirePaymentQrService.cs
    |-- StructuredWirePayloadBuilder.cs
    |-- WirePaymentQrService.cs
    `-- WirePayloadBuildResult.cs
```

`Home.razor` demonstrates reuse with:

```razor
<WirePaymentQr />
```

The registrations in `Program.cs` are:

```csharp
services.AddSingleton<IbanValidator>();
services.AddSingleton<EpcQrPayloadBuilder>();
services.AddSingleton<StructuredWirePayloadBuilder>();
services.AddSingleton<IWirePaymentQrService, WirePaymentQrService>();
```

### EPC versus generic wire QR

Auto mode creates an EPC/SEPA QR only when the payment is EUR, the beneficiary
and IBAN are valid, and every supplied field can be represented without loss.
The EPC payload uses version `002`, UTF-8 character set `1`, identification
`SCT`, EPC field ordering, LF separators, ECC M, and the 331-byte limit from
[EPC069-12 v3.1](https://www.europeanpaymentscouncil.eu/document-library/guidance-documents/quick-response-code-guidelines-enable-data-capture-initiation).

If the currency or supplied fields are not EPC-compatible, Auto mode creates a
deterministically ordered structured-text QR instead. Explicit EPC mode returns
all compatibility errors rather than discarding fields.

The payment card masks the IBAN by default. The full IBAN remains in the QR
payload where required. The service never logs full payment payloads, image
bytes, Base64 data, or a full IBAN; exception logs use a masked IBAN only.

The generated QR is payment-entry data, not recipient verification. Always
verify beneficiary and bank details before submitting a transfer.

## Build and run on Windows

```powershell
Set-Location QrLicenseGenerator
dotnet restore
dotnet build .\QrLicenseGenerator.csproj -f net10.0-windows
dotnet run --project .\QrLicenseGenerator.csproj -f net10.0-windows
```

Run the module tests from the repository parent folder:

```powershell
Set-Location ..\QrLicenseGenerator.Tests
dotnet test
```

If the installed SDK changes, inspect `TargetFrameworks` in
`QrLicenseGenerator.csproj` and use its Windows target in the last two commands.

## PNG export location

On Windows, **Save PNG** opens the native save-file dialog, initially suggesting
the Pictures library and a sanitized name such as:

```text
qr-android-att-08d-3k2.png
```

The user chooses the final folder and filename. After saving, the exact path is
shown in the app's status area.

## Troubleshooting a blank page or Razor error

1. Build the exact Windows target and resolve the first compiler error:

   ```powershell
   dotnet build .\QrLicenseGenerator.csproj -f net10.0-windows
   ```

2. Confirm `MainForm.cs` still adds `BlazorWebView` with the `Components.Routes`
   root component. Do not host `Home` directly in the native form.
3. Confirm `wwwroot/index.html` loads `css/app.css` and
   `_framework/blazor.webview.js`.
4. Run a Debug build and inspect the Visual Studio or terminal debug output.
   `AddBlazorWebViewDeveloperTools()` and debug logging are enabled in Debug.
5. If generated assets are stale, run:

   ```powershell
   dotnet clean
   dotnet restore
   dotnet build .\QrLicenseGenerator.csproj -f net10.0-windows
   ```

Generation and save failures are caught and displayed in the status area. Full
generation exception details are also logged through `ILogger<QrImageService>`.
