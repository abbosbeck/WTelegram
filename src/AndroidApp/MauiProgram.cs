namespace WTelegram.AndroidApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        WTelegram.Helpers.Log = (level, message) =>
            System.Diagnostics.Debug.WriteLine($"WTelegram [{level}]: {message}");

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>();

        builder.Services.AddSingleton<AndroidTelegramClient>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
    }
}
