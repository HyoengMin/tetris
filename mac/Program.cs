using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Simple;

namespace TetrisMac
{
    public class App : Application
    {
        public override void Initialize() { Name = "테트리스"; Styles.Add(new SimpleTheme()); }

        public override void OnFrameworkInitializationCompleted()
        {
            IClassicDesktopStyleApplicationLifetime desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null)
            {
                GameWindow window = new GameWindow(new GameView(GameView.DefaultBestFile, GameSound.Create()));
                desktop.MainWindow = window;
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;   // 창을 닫으면 맥에서도 앱을 끝냄
                desktop.Exit += delegate { window.View.Shutdown(); };    // Cmd+Q로 끝낼 때도 점수를 저장
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    public class GameWindow : Window
    {
        public readonly GameView View;

        public GameWindow(GameView view)
        {
            View = view;
            Title = "테트리스";
            Background = new SolidColorBrush(GameView.Bg);
            Content = view;
            MinWidth = 400; MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            double s = 1.1;
            var screen = Screens.Primary;
            if (screen != null)
                s = Math.Min(s, Math.Min(screen.WorkingArea.Height / screen.Scaling * 0.88 / GameView.VH,
                                         screen.WorkingArea.Width / screen.Scaling * 0.9 / GameView.VW));
            Width = GameView.VW * s; Height = GameView.VH * s;

            Opened += delegate { View.Focus(); };
            Activated += delegate { View.Focus(); };
            Deactivated += delegate { View.LoseFocus(); };
            Closing += delegate { View.SaveBest(); };
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        }
    }
}
