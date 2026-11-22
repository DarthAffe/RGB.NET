using System.Globalization;
using System.IO;
using System.Text;
using BenchmarkDotNet.Attributes;
using RGB.NET.Layout;

namespace RGB.NET.Benchmarks;

[MemoryDiagnoser]
public class LayoutBenchmark
{
    #region Constants

    private const int LED_COUNT = 100;

    #endregion

    #region Properties & Fields

    private byte[] _layout = [];

    #endregion

    #region Methods

    [GlobalSetup]
    public void Setup()
    {
        StringBuilder xml = new();
        xml.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        xml.Append("<Device xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">");
        xml.Append("<Name>Benchmark</Name><Type>Keyboard</Type><Vendor>RGB.NET</Vendor><Model>Benchmark</Model>");
        xml.Append("<Width>200</Width><Height>100</Height><LedUnitWidth>19</LedUnitWidth><LedUnitHeight>19</LedUnitHeight>");
        xml.Append("<Leds>");
        for (int i = 0; i < LED_COUNT; i++)
        {
            string x = ((i % 10) == 0) ? "0" : "+";
            string y = ((i % 10) == 0) ?((i / 10) * 19).ToString(CultureInfo.InvariantCulture) : "=";
            xml.Append(CultureInfo.InvariantCulture, $"<Led Id=\"Custom{i + 1}\"><X>{x}</X><Y>{y}</Y></Led>");
        }
        xml.Append("</Leds></Device>");

        _layout = Encoding.UTF8.GetBytes(xml.ToString());
    }

    [Benchmark]
    public DeviceLayout? Load()
    {
        using MemoryStream stream = new(_layout);
        return DeviceLayout.Load(stream);
    }

    #endregion
}
