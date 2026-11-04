using System.Text.RegularExpressions;

namespace ConcreteSalesRadar.Models.Entities;

/// <summary>
/// Categoría de obra: agrupa los tipos de permiso y de proyecto de todas las fuentes en pocas
/// familias para el pipeline del dashboard. Se guarda en inglés en la columna Categoria.
/// Se asigna por palabras clave sobre el tipo, el nombre y la nota; el orden de las reglas
/// importa porque gana la primera que coincide.
/// </summary>
public static class CategoriaObra
{
    public const string ResidentialNew = "Residential New Construction";
    public const string CommercialIndustrialNew = "Commercial & Industrial New Construction";
    public const string Multifamily = "Multifamily";
    public const string FoundationStructure = "Foundation & Structure";
    public const string FlatworkExteriors = "Flatwork & Exteriors";
    public const string RoadPaving = "Road & Paving Infrastructure";
    public const string AdditionsRemodeling = "Additions & Remodeling";
    public const string MepInstallations = "MEP Installations";
    public const string Demolition = "Demolition";
    public const string ChangeOfUse = "Change of Use & Occupancy";
    public const string SignsOther = "Signs & Other";
    public const string SinClasificar = "Unclassified";

    /// <summary>Tipos de proyecto del propio sistema. Se resuelven antes que las reglas de texto.</summary>
    private static readonly Dictionary<string, string> TiposDeProyecto = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Residential"] = ResidentialNew,
        ["Multifamily"] = Multifamily,
        ["Commercial"] = CommercialIndustrialNew,
        ["Industrial"] = CommercialIndustrialNew,
        ["Warehouse"] = CommercialIndustrialNew,
        ["Data Center"] = CommercialIndustrialNew,
        ["Road / Paving"] = RoadPaving,
    };

    // Reglas de texto, en orden de prioridad (lo más específico primero).
    private static readonly Regex Demolicion = Rx(@"\bdemoli");
    private static readonly Regex CambioUso = Rx(@"\bchange\s+of\s+use\b|\boccupancy\b|\brestore\s+and\b");
    private static readonly Regex Letreros = Rx(@"\bsigns?\b|\bexpress\s+permit\b|\barchitectural\s+review\b|\bsvc\b");
    private static readonly Regex Instalaciones = Rx(@"\bplumbing\b|\belectrical\b|\bmechanical\b|\bsolar\b|\bpv\b|\binstall");
    private static readonly Regex Cimentacion = Rx(@"\bfoundations?\b|\bsheeting\b|\bshoring\b|\bbridges?\b|\bpodium\b");
    private static readonly Regex Exteriores = Rx(@"\bdriveways?\b|\bside\s?walks?\b|\bdrive\s+approach\b|\bparking\s?lots?\b|\bparking\s+(area|structure|garage)s?\b|\bpools?\b|\bswimming\b|\bfence");
    private static readonly Regex Vial = Rx(@"\broads?\b|\broadways?\b|\bhighway\b|\barterials?\b|\binterchange\b|\bintersection\b|\btoll\b|\bfrontage\b|\bramps?\b|\bconnectors?\b|\bpav(e[sd]?|ing|ements?)\b|\bresurface\b|\bsurfacing\b|\brailroad\b|\bpedestrian\b|\bbicycle\b|\btransportation\b|\bpreventive\s+maintenance\b");
    private static readonly Regex Ampliacion = Rx(@"\badditions?\b|\balter(ation)?\b|\badd\b|\brenovation\b|\bremodel|\brepair\b|\bexisting\s+bldg\b");
    private static readonly Regex Multifamiliar = Rx(@"\bmulti[\s-]?family\b");
    private static readonly Regex Residencial = Rx(@"\bresidential\b|\bsingle\s?family\b|\badu\b|\(r\)");
    private static readonly Regex Comercial = Rx(@"\bcommercial\b|\bindustrial\b|\(c\)");
    private static readonly Regex ComercialDirecto = Rx(@"\bcom\b|\bwarehouses?\b|\bdata\s?centers?\b|\bcell\s+tower\b");
    private static readonly Regex ObraNueva = Rx(@"\bnew\b|\bconstruct|\bbuild|\bshell\b|\bdetached\b|\battached\b|\badu\b");
    private static readonly Regex NuevaConstruccion = Rx(@"\bnew\s+(construction|building)\b");

    private static Regex Rx(string patron) => new(patron, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Devuelve la categoría de una obra a partir de su tipo, nombre y nota.</summary>
    public static string Clasificar(string? tipo, string? nombre, string? nota)
    {
        if (!string.IsNullOrWhiteSpace(tipo) && TiposDeProyecto.TryGetValue(tipo.Trim(), out var directa))
            return directa;

        var texto = string.Join(" | ", new[] { tipo, nombre, nota }.Where(t => !string.IsNullOrWhiteSpace(t)));
        if (texto.Length == 0) return SinClasificar;

        if (Demolicion.IsMatch(texto)) return Demolition;
        if (CambioUso.IsMatch(texto)) return ChangeOfUse;
        if (Letreros.IsMatch(texto)) return SignsOther;
        if (Instalaciones.IsMatch(texto)) return MepInstallations;
        if (Cimentacion.IsMatch(texto)) return FoundationStructure;
        if (Exteriores.IsMatch(texto)) return FlatworkExteriors;
        if (Vial.IsMatch(texto)) return RoadPaving;
        if (Ampliacion.IsMatch(texto)) return AdditionsRemodeling;
        if (Multifamiliar.IsMatch(texto)) return Multifamily;
        if (ComercialDirecto.IsMatch(texto) || (Comercial.IsMatch(texto) && ObraNueva.IsMatch(texto)))
            return CommercialIndustrialNew;
        if (Residencial.IsMatch(texto) && ObraNueva.IsMatch(texto)) return ResidentialNew;
        if (NuevaConstruccion.IsMatch(texto)) return ResidentialNew;

        return SinClasificar;
    }
}
