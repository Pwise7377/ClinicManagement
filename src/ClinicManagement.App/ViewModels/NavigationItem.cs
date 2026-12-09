namespace ClinicManagement.App.ViewModels;

public sealed record NavigationItem(string Id, string Title, string IconName)
{
    public string IconUri => $"/ClinicManagement.App;component/Assets/Shell/{IconName}.png";
}
