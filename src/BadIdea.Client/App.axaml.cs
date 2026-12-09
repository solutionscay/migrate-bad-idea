using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace BadIdea.Client;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var model = new MainViewModel(ClientSettings.Load());
            desktop.MainWindow = new MainWindow { DataContext = model };
            desktop.MainWindow.Opened += (_, _) => model.ConnectCommand.Execute(null);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
