namespace RGB.NET.Devices.SteelSeries;

[System.AttributeUsage(System.AttributeTargets.Field)]
internal sealed class APIName(string name) : System.Attribute
{
    #region Properties & Fields

    public string Name { get; set; } = name;

    #endregion
}