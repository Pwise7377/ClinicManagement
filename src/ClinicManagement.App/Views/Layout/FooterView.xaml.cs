using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ClinicManagement.App.Views.Layout;

public partial class FooterView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public FooterView()
    {
        InitializeComponent();
        _timer.Tick += UpdateClock;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateClock(this, EventArgs.Empty);
        _timer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => _timer.Stop();

    private void UpdateClock(object? sender, EventArgs e) =>
        Clock.Text = DateTime.Now.ToString("'Hệ thống: 'HH:mm:ss' | 'dd/MM/yyyy", CultureInfo.InvariantCulture);
}
