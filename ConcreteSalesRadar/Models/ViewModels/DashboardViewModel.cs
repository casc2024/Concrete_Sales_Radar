using ConcreteSalesRadar.Models.Entities;

namespace ConcreteSalesRadar.Models.ViewModels;

public class DashboardViewModel
{
    // Filtros
    public string? Zona { get; set; }
    public int Radio { get; set; } = 50;
    public decimal PresupuestoMin { get; set; }
    public string? Tipo { get; set; }
    public string? Busqueda { get; set; }
    public string? Antiguedad { get; set; }   // new | active | mature
    public string? Contacto { get; set; }       // yes | no

    /// <summary>Categoría de obra seleccionada en el pipeline (filtra solo la tabla). Vacío = todas.</summary>
    public string? Categoria { get; set; }

    /// <summary>
    /// Modo "empresas buscando concreto": contratistas/empresas con contacto (teléfono o email),
    /// obra aún disponible (con fecha de inicio próxima/reciente, en proceso de permisos).
    /// </summary>
    public bool SoloBuscandoConcreto { get; set; }

    public List<Proyecto> Proyectos { get; set; } = new();

    /// <summary>Campos de la grilla que este usuario puede ver, según su membresía.</summary>
    public HashSet<string> CamposVisibles { get; set; } =
        new(CamposProyecto.Claves, StringComparer.OrdinalIgnoreCase);

    /// <summary>True si el campo debe mostrarse para el usuario actual.</summary>
    public bool Ver(string clave) => CamposVisibles.Contains(clave);

    // Paginación (10 registros por página)
    public int Pagina { get; set; } = 1;
    public const int TamanoPagina = 10;
    public int TotalRegistros { get; set; }
    public int TotalPaginas { get; set; }

    // KPIs
    public int TotalObras { get; set; }
    public decimal PresupuestoTotal { get; set; }
    public int YardasTotal { get; set; }
    public int Calientes { get; set; }
    public int ConContacto { get; set; }

    // Agregados
    public List<(string Tipo, int Cantidad)> PorTipo { get; set; } = new();
    public List<(string Categoria, int Cantidad)> PorCategoria { get; set; } = new();

    /// <summary>Volumen (yardas) por categoría de obra + su % del total, para las barras del pipeline.</summary>
    public List<(string Categoria, int Yardas, int Pct)> PorCategoriaYardas { get; set; } = new();

    /// <summary>Obras dadas de alta hoy (para el indicador "+N hoy" de Obras encontradas).</summary>
    public int NuevasHoy { get; set; }
    public int PrioridadAlta { get; set; }
    public int PrioridadMedia { get; set; }
    public int PrioridadBaja { get; set; }

    public static readonly string[] TiposObra =
    {
        "Residential", "Multifamily", "Industrial", "Warehouse",
        "Data Center", "Road / Paving", "Commercial", "Municipal"
    };
}
