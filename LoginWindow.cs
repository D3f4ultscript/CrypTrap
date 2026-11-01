using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CrypTrap.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CrypTrap;

// Opens roblox.com/login in a clean, temporary browser profile and returns the login token once the user is signed in.
public class LoginWindow : Window
{
    private readonly WebView2 _web = new();
    private readonly TextBlock _hint = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TaskCompletionSource<string?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string _folder = Path.Combine(Paths.Base, "WebView", Guid.NewGuid().ToString("N"));
    private bool _checking;
    private bool _closed;

    private LoginWindow(Window? owner)
    {
        Title = "Add Roblox account";
        Width = 520;
        Height = 740;
        MinWidth = 420;
        MinHeight = 560;
        Background = (System.Windows.Media.Brush)Application.Current.Resources["Bg"];
        Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Text"];
        if (owner != null && owner.IsVisible)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/icon.png")); } catch { }

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(_web);
        _hint.Text = "Log in like you normally do (2FA works too). This window closes by itself when you are in.";
        _hint.TextWrapping = TextWrapping.Wrap;
        _hint.Margin = new Thickness(16, 10, 16, 12);
        _hint.FontSize = 12;
        _hint.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Muted"];
        Grid.SetRow(_hint, 1);
        grid.Children.Add(_hint);
        Content = grid;

        Loaded += async (_, _) =>
        {
            try { await StartAsync(); }
            catch (Exception e) { Log.Write("Login window error: " + e.Message); }
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _poll.Stop();
            _done.TrySetResult(null);
            try { _web.Dispose(); } catch { }
            _ = CleanupAsync();
        };
        _poll.Tick += async (_, _) => await CheckAsync();
    }

    private async Task StartAsync()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var env = await CoreWebView2Environment.CreateAsync(null, _folder);
            await _web.EnsureCoreWebView2Async(env);
            _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _web.CoreWebView2.Navigate("https://www.roblox.com/login");
            _poll.Start();
        }
        catch (Exception e)
        {
            Log.Write("Browser login could not start: " + e.Message);
            if (_closed) return;
            _done.TrySetException(new Exception("The built-in browser could not start. It needs the Microsoft Edge WebView2 runtime (included in Windows 11). You can also paste a token instead.\n\n" + e.Message));
            try { Close(); } catch { }
        }
    }

    private async Task CheckAsync()
    {
        if (_closed || _checking || _web.CoreWebView2 == null) return;
        _checking = true;
        try
        {
            var cookies = await _web.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
            var c = cookies.FirstOrDefault(x => x.Name == ".ROBLOSECURITY");
            if (c != null && c.Value.Length > 50)
            {
                _poll.Stop();
                _hint.Text = "Logged in. Saving the account...";
                _done.TrySetResult(c.Value);
                try { Close(); } catch { }
            }
        }
        catch (Exception e) { Log.Write("Cookie check failed: " + e.Message); }
        finally { _checking = false; }
    }

    private async Task CleanupAsync()
    {
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(1500);
            try
            {
                if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
                return;
            }
            catch { }
        }
    }

    public static Task<string?> GetTokenAsync(Window? owner)
    {
        var win = new LoginWindow(owner);
        win.Show();
        return win._done.Task;
    }
}
