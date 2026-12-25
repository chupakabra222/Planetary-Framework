using System.Xml.Linq;
using System.Globalization;

namespace Planetary.Simulation.Processes;

public sealed record MaterialProcess(string Id, string Input, string Output,
    double InputKgPerSecond, double OutputKgPerSecond)
{
    public static MaterialProcess Parse(string xml)
    {
        // DTD and external entities are prohibited, including in third-party addon files.
        using var text = new StringReader(xml);
        using var reader = System.Xml.XmlReader.Create(text, new System.Xml.XmlReaderSettings
        { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 100_000 });
        var root = XElement.Load(reader);
        if (root.Name != "MaterialProcess" || root.HasElements) throw new FormatException("Expected a MaterialProcess element without child elements.");
        string[] names = ["id", "input", "output", "inputKgPerSecond", "outputKgPerSecond"];
        if (root.Attributes().Any(a => !names.Contains(a.Name.ToString()))) throw new FormatException("Unknown process attribute.");
        string Get(string name) => (string?)root.Attribute(name) is { Length: > 0 } value ? value : throw new FormatException($"Missing {name}.");
        var process = new MaterialProcess(Get("id"), Get("input"), Get("output"),
            double.Parse(Get("inputKgPerSecond"), CultureInfo.InvariantCulture),
            double.Parse(Get("outputKgPerSecond"), CultureInfo.InvariantCulture));
        if (process.Input == process.Output || !double.IsFinite(process.InputKgPerSecond) || process.InputKgPerSecond <= 0 ||
            !double.IsFinite(process.OutputKgPerSecond) || process.OutputKgPerSecond <= 0 ||
            process.OutputKgPerSecond != process.InputKgPerSecond)
            throw new FormatException("This executor only supports distinct reservoirs and mass-conservative 1:1 transfer.");
        return process;
    }

    // Pure reservoir transfer: not chemistry, not energy-free gas synthesis.
    // Caller owns reservoirs and serializes access.
    public double Execute(IDictionary<string, double> reservoirs, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!reservoirs.TryGetValue(Input, out double available) || !reservoirs.TryGetValue(Output, out double destination) ||
            !double.IsFinite(available) || available < 0 || !double.IsFinite(destination) || destination < 0)
            throw new ArgumentException("Missing or invalid reservoirs.");
        double requested = InputKgPerSecond * seconds;
        if (!double.IsFinite(requested)) throw new ArgumentOutOfRangeException(nameof(seconds));
        double transferred = Math.Min(available, requested);
        if (!double.IsFinite(destination + transferred)) throw new ArgumentOutOfRangeException(nameof(reservoirs));
        reservoirs[Input] = available - transferred;
        reservoirs[Output] = destination + transferred;
        return transferred;
    }
}
