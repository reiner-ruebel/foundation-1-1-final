namespace Foundation.Dotnet.Application.Settings;

public enum FoundationSettingScope
{
    User = 0,
    Global = 1
}

public enum FoundationSettingValueType
{
    Boolean = 0,
    String = 1,
    Enum = 2,
    Number = 3,
    Json = 4
}

public enum FoundationSettingSource
{
    ManifestDefault = 0,
    GlobalDefault = 1,
    UserOverride = 2
}
