using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace OpenProStreetLauncher
{
    public class App : Application
    {
        public override void Initialize() => AvaloniaXamlLoader.Load(this);

        public static void ApplyTheme(string theme)
        {
            if (Current == null) return;
            Current.RequestedThemeVariant = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)
                ? ThemeVariant.Light
                : string.Equals(theme, "System", StringComparison.OrdinalIgnoreCase)
                    ? ThemeVariant.Default
                    : ThemeVariant.Dark;
        }

        public override void OnFrameworkInitializationCompleted()
        {
            ApplyTheme(LauncherSettings.Theme);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.MainWindow = new MainWindow();
            base.OnFrameworkInitializationCompleted();
        }
    }
}
