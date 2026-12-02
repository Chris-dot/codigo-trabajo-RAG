namespace Rag.Ingestion.Parsing;

/// <summary>Position of an article in the code's hierarchy: Libro › Título › Capítulo › Párrafo.</summary>
public sealed record StructurePath(string? Libro, string? Titulo, string? Capitulo, string? Parrafo)
{
    public static StructurePath Root { get; } = new(null, null, null, null);

    public StructurePath WithLibro(string libro) => new(libro, null, null, null);

    public StructurePath WithTitulo(string titulo) => this with { Titulo = titulo, Capitulo = null, Parrafo = null };

    public StructurePath WithCapitulo(string capitulo) => this with { Capitulo = capitulo, Parrafo = null };

    public StructurePath WithParrafo(string parrafo) => this with { Parrafo = parrafo };

    /// <summary>Short breadcrumb using heading labels only, e.g. "Libro I, Título V".</summary>
    public string ToBreadcrumb()
    {
        string?[] parts = [Label(Libro), Label(Titulo), Label(Capitulo), Label(Parrafo)];
        return string.Join(", ", parts.Where(p => p is not null));
    }

    // "LIBRO I - DEL CONTRATO INDIVIDUAL" -> "Libro I"; "TITULO PRELIMINAR" -> "Título Preliminar"
    private static string? Label(string? heading)
    {
        if (string.IsNullOrWhiteSpace(heading))
        {
            return null;
        }

        var label = heading.Split(" - ", 2)[0].Trim();
        var space = label.IndexOf(' ');
        var kind = space < 0 ? label : label[..space];
        var number = space < 0 ? string.Empty : label[(space + 1)..].Trim();

        var normalizedKind = kind.ToUpperInvariant() switch
        {
            "LIBRO" => "Libro",
            "TITULO" or "TÍTULO" => "Título",
            "CAPITULO" or "CAPÍTULO" => "Capítulo",
            "PARRAFO" or "PÁRRAFO" => "Párrafo",
            "ARTICULOS" or "ARTÍCULOS" => "Artículos",
            "DISPOSICIONES" => "Disposiciones",
            _ => kind,
        };

        var normalizedNumber = number.ToUpperInvariant() switch
        {
            "PRELIMINAR" => "Preliminar",
            "FINAL" => "Final",
            "TRANSITORIOS" => "transitorios",
            "TRANSITORIAS" => "transitorias",
            _ => number,
        };

        return normalizedNumber.Length == 0 ? normalizedKind : $"{normalizedKind} {normalizedNumber}";
    }
}
