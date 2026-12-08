using System.Windows;
using System.Windows.Media.Animation;
using CrypTrap.Services;

namespace CrypTrap;

public partial class LaunchWindow : Window
{
    // Counts launches in progress, so the app does not exit while no window is visible yet.
    internal static int Launching;

    private LaunchWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    private void Apply(string text, double percent)
    {
        Status.Text = text;
        if (percent > 0 && percent < 100)
        {
            Ring.IsIndeterminate = false;
            Ring.AnimateTo(percent);
            Percent.Text = $"{percent:0}%";
        }
        else Percent.Text = "";
    }

    private void Finish()
    {
        Ring.IsIndeterminate = false;
        Ring.AnimateTo(100);
        Status.Text = "Have fun!";
    }

    // The launch starts at once. The window only opens when it takes longer than 400 ms (download, login, dialogs).
    public static async Task RunAsync(string uri)
    {
        Launching++;
        LaunchWindow? win = null;
        var text = "Starting...";
        double percent = 0;
        var progress = new Progress<(string Text, double Percent)>(p =>
        {
            text = p.Text;
            percent = p.Percent;
            win?.Apply(text, percent);
        });
        try
        {
            var task = Launcher.LaunchActiveAsync(uri, progress);
            if (await Task.WhenAny(task, Task.Delay(400)) != task)
            {
                win = new LaunchWindow();
                win.Show();
                win.Apply(text, percent);
            }
            await task;
            if (win != null)
            {
                win.Finish();
                await Task.Delay(1000);
            }
        }
        catch (LaunchCancelled) { }
        catch (Exception e)
        {
            Log.Write("Launch failed: " + e.Message);
            win?.Hide();
            Dialog.Info(null, "Launch failed", e.Message);
        }
        finally
        {
            win?.Close();
            Launching--;
        }
    }
}
