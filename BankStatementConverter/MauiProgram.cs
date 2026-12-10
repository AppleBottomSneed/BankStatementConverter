using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Storage;
using Microsoft.Extensions.Logging;

namespace BankStatementConverter
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .UseMauiCommunityToolkit()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            // Backend: PDF -> transactions. One instance shared by the whole app.
            builder.Services.AddSingleton<Core.StatementConverter>();

            // "Save as..." dialog from CommunityToolkit.Maui (MAUI has no built-in save dialog).
            builder.Services.AddSingleton(FileSaver.Default);

            // Registering the page lets Shell create it through DI, so its constructor
            // receives the services above instead of needing a parameterless constructor.
            builder.Services.AddTransient<MainPage>();

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
