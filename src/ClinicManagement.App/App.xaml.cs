using System.Windows;
using ClinicManagement.App.ViewModels;
using ClinicManagement.App.Views.Authentication;

namespace ClinicManagement.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MainWindow = CreateStartupWindow(e.Args);
        MainWindow.Show();
    }

    private static Window CreateStartupWindow(string[] args)
    {
#if DEBUG
        foreach (var argument in args)
        {
            ShellRole? role = argument switch
            {
                "--preview=Admin" => ShellRole.Admin,
                "--preview=Doctor" => ShellRole.Doctor,
                "--preview=Receptionist" => ShellRole.Receptionist,
                _ => null
            };
            if (role.HasValue)
            {
                return new MainWindow(new MainViewModel(role, "Tài khoản xem thử"));
            }
        }
#endif
        return new LoginWindow();
    }
}
