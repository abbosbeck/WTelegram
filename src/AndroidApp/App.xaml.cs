using Microsoft.Extensions.DependencyInjection;

namespace WTelegram.AndroidApp;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly Page _rootPage;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _rootPage = new NavigationPage(services.GetRequiredService<MainPage>())
        {
            BarBackgroundColor = Color.FromArgb("#F3F6FB"),
            BarTextColor = Color.FromArgb("#172033")
        };
    }

    protected override Window CreateWindow(IActivationState? activationState) => new(_rootPage);
}
