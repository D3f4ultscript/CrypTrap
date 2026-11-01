using System.Windows;
using System.Windows.Media.Animation;
using CrypTrap.Services;

namespace CrypTrap;

public partial class LaunchWindow : Window
{
    public LaunchWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    public async Task RunAsync(string uri)
    {
        try
        {
            var progress = new Progress<(string Text, double Percent)>(p =>
            {
                Status.Text = p.Text;
                if (p.Percent > 0 && p.Percent < 100)
                {
                    Ring.IsIndeterminate = false;
                    Ring.AnimateTo(p.Percent);
                    Percent.Text = $"{p.Percent:0}%";
                }
                else Percent.Text = "";
            });
            await Launcher.LaunchActiveAsync(uri, progress);
            Ring.IsIndeterminate = false;
            Ring.AnimateTo(100);
            Status.Text = "Have fun!";
            await Task.Delay(1000);
        }
        catch (LaunchCancelled) { }
        catch (Exception e)
        {
            Log.Write("Launch failed: " + e.Message);
            Hide();
            Dialog.Info(null, "Launch failed", e.Message);
        }
        finally { Close(); }
    }
}
