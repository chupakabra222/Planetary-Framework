using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Planetary.Core;

namespace Planetary.Simulation.Processes;

// Deliberately small, typed settings contract; no formulas or executable XML.
public static class ClimateDefinition
{
    public static ClimateSettings Parse(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16384 });
        var root = XElement.Load(reader);
        string[] allowed = ["solarFlux", "atmosphericEmissivity", "initialTemperature", "waterKgPerSquareMeter",
            "horizontalDiffusivity", "rotationHours"];
        if (root.Name != "Climate" || root.HasElements || root.Attributes().Any(a => !allowed.Contains(a.Name.LocalName) || a.Name.Namespace != XNamespace.None))
            throw new FormatException("Unknown climate definition element or attribute.");
        if (!string.IsNullOrWhiteSpace(root.Value)) throw new FormatException("Climate definition cannot contain text.");
        double Value(string name, double fallback) => root.Attribute(name) is { } a ?
            double.Parse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture) : fallback;
        var result = new ClimateSettings(SolarFlux: Value("solarFlux",1361), AtmosphericEmissivity: Value("atmosphericEmissivity",.78),
            InitialTemperature: Value("initialTemperature",280), WaterKgPerSquareMeter: Value("waterKgPerSquareMeter",100),
            HorizontalDiffusivity: Value("horizontalDiffusivity",1e5), RotationHours: Value("rotationHours",24));
        result.Validate(); return result;
    }
}
