using System.Windows;
namespace EyeRest.App;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e) { base.OnStartup(e); Shutdown(42); }
}
