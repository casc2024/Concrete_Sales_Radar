using ConcreteSalesRadar.Models.Entities;

namespace ConcreteSalesRadar.Models.ViewModels;

/// <summary>
/// Filtros y resultados del mantenimiento de usuarios del panel de administración.
/// Incluye KPIs calculados sobre datos reales (registros, suscripciones, verificación de correo).
/// </summary>
public class AdminUsuariosViewModel
{
    // Filtros
    public string? Nombre { get; set; }
    public string? Apellido { get; set; }
    public string? Compania { get; set; }
    public string? Buscar { get; set; }   // nombre / apellido / correo
    public string? Plan { get; set; }      // nombre de membresía
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }

    public List<Usuario> Usuarios { get; set; } = new();
    public List<string> Planes { get; set; } = new();

    // KPIs (reales)
    public int TotalRegistrados { get; set; }
    public int NuevosMes { get; set; }
    public int SuscripcionesActivas { get; set; }
    public int VencidasEnRiesgo { get; set; }
    public int CorreoVerificadas { get; set; }
    public int CorreoVerificadoPct { get; set; }
    public int Admins { get; set; }
    public int Operadores { get; set; }
    public List<string> PlanesActivos { get; set; } = new();
}
