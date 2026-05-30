using System.Windows;

namespace DeNano.App;

public partial class App : Application
{
    // Theme is locked to Dark via the ThemesDictionary in App.xaml.
    // We don't auto-follow system theme — Light mode without backdrop transparency
    // doesn't look the way we want, so dark is the consistent product identity.
}
