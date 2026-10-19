using System.Globalization;
using System.Text;
using DocView.Imaging.Rasterization.BidiVendor;

namespace DocView.Imaging.Rasterization;

/// <summary>Неизменные данные направлений и скобок Unicode 17 внутри рабочего процесса, независимые от локали установленной ОС.</summary>
/// <remarks>AnnotationBidiParagraph borrows this table. Only bounded embedded, pinned UCD files are read;
/// no document, network, native handle or reload is retained. Missing-range defaults are applied before
/// explicit assignments, including unassigned code points reserved for right-to-left scripts.</remarks>
internal sealed class UnicodeBidiProperties
{
    private const int ScalarCount = 0x110000;
    private readonly Directionality[] types = new Directionality[ScalarCount];
    private readonly Dictionary<int, Bracket> brackets = [];
    private static readonly Lazy<UnicodeBidiProperties> instance = new(() => new());

    /// <summary>Одна неизменная таблица свойств рабочего процесса; инициализация владеет и закрывает оба потока ресурсов.</summary>
    internal static UnicodeBidiProperties Instance => instance.Value;

    /// <summary>Заимствованные свойства символов Unicode; вызывающая сторона уже проверила UTF-16 и границы кодовых точек.</summary>
    internal (Directionality Type, PairedBracketType BracketType, int BracketValue) Get(int scalar)
    {
        if ((uint)scalar >= ScalarCount) throw new InvalidDataException("Invalid annotation Unicode scalar.");
        return brackets.TryGetValue(scalar, out var bracket)
            ? (types[scalar], bracket.Type, bracket.Value) : (types[scalar], PairedBracketType.n, 0);
    }

    private UnicodeBidiProperties()
    {
        var lines = ReadLines("DocView.Bidi.Classes");
        foreach (string line in lines)
        {
            const string marker = "# @missing:";
            if (line.StartsWith(marker, StringComparison.Ordinal)) SetRange(line[marker.Length..]);
        }
        foreach (string line in lines)
        {
            string assignment = line.Split('#', 2)[0].Trim();
            if (assignment.Length != 0) SetRange(assignment);
        }
        foreach (string line in ReadLines("DocView.Bidi.Brackets"))
        {
            string assignment = line.Split('#', 2)[0].Trim();
            if (assignment.Length == 0) continue;
            string[] fields = assignment.Split(';', StringSplitOptions.TrimEntries);
            if (fields.Length != 3 || !Enum.TryParse(fields[2], out PairedBracketType type) || type == PairedBracketType.n)
                throw new InvalidDataException("Invalid embedded bidi bracket data.");
            int scalar = Scalar(fields[0]), pair = Scalar(fields[1]);
            // RichTextKit сопоставляет открывающие пары с закрывающими скалярными значениями по каноническим скобкам Unicode.
            int value = type == PairedBracketType.o ? pair : scalar;
            value = value switch { 0x3008 => 0x2329, 0x3009 => 0x232a, _ => value };
            if (!brackets.TryAdd(scalar, new(type, value)) || brackets.Count > 512)
                throw new InvalidDataException("Invalid embedded bidi bracket count.");
        }
    }

    /// <summary>Применяет доверенные диапазоны ресурсов строгим разбором; неверные поставляемые данные не заменяются угаданным направлением.</summary>
    private void SetRange(string assignment)
    {
        string[] fields = assignment.Split(';', StringSplitOptions.TrimEntries);
        if (fields.Length != 2) throw new InvalidDataException("Invalid embedded bidi class data.");
        string name = fields[1] switch
        {
            "Left_To_Right" => "L",
            "Right_To_Left" => "R",
            "Arabic_Letter" => "AL",
            "European_Terminator" => "ET",
            _ => fields[1]
        };
        if (!Enum.TryParse(name, out Directionality type) || type > Directionality.TYPE_MAX)
            throw new InvalidDataException("Invalid embedded bidi class.");
        string[] bounds = fields[0].Split("..", StringSplitOptions.None);
        if (bounds.Length is < 1 or > 2) throw new InvalidDataException("Invalid embedded bidi range.");
        int first = Scalar(bounds[0]), last = bounds.Length == 1 ? first : Scalar(bounds[1]);
        if (first > last) throw new InvalidDataException("Invalid embedded bidi range order.");
        Array.Fill(types, type, first, last - first + 1);
    }

    private static int Scalar(string value) => int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int scalar)
        && (uint)scalar < ScalarCount ? scalar : throw new InvalidDataException("Invalid embedded bidi scalar.");

    /// <summary>Ограничивает даже доверенные входные данные поставки; временные строки и владение потоками заканчиваются при инициализации.</summary>
    private static string[] ReadLines(string name)
    {
        using var stream = typeof(UnicodeBidiProperties).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Embedded bidi data is unavailable.");
        if (stream.Length is <= 0 or > 512 * 1024) throw new InvalidDataException("Invalid embedded bidi data length.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        string[] lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length > 6000 || lines.Any(line => line.Length > 1024))
            throw new InvalidDataException("Invalid embedded bidi data rows.");
        return lines;
    }

    private readonly record struct Bracket(PairedBracketType Type, int Value);
}
