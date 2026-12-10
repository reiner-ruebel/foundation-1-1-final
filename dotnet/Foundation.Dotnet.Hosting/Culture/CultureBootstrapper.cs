namespace Foundation.Dotnet.Hosting.Culture;

public static class CultureBootstrapper
{
    public static void UseInvariantCulture()
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
