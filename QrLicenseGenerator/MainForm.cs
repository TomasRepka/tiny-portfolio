using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using QrLicenseGenerator.Components;

namespace QrLicenseGenerator;

public sealed class MainForm : Form
{
    public MainForm(IServiceProvider services)
    {
        Text = "QR License Generator";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(960, 700);
        Size = new Size(1440, 960);

        var blazorWebView = new BlazorWebView
        {
            Dock = DockStyle.Fill,
            HostPage = "wwwroot/index.html",
            Services = services
        };

        blazorWebView.RootComponents.Add(new RootComponent("#app", typeof(Routes), null));

        Controls.Add(blazorWebView);
    }
}
