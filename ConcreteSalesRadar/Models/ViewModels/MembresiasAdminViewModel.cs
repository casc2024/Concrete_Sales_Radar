using ConcreteSalesRadar.Models.Entities;

namespace ConcreteSalesRadar.Models.ViewModels;

/// <summary>
/// Catálogo admin de membresías + KPIs comerciales calculados sobre datos reales
/// (suscriptores activos por plan, MRR, ARR, ARPU).
/// </summary>
public class MembresiasAdminViewModel
{
    public List<PlanFila> Planes { get; set; } = new();

    public int PlanesActivos { get; set; }
    public int TotalPlanes { get; set; }
    public int SuscripcionesTotales { get; set; }
    public string? PlanPopular { get; set; }
    public decimal Mrr { get; set; }
    public decimal Arr { get; set; }
    public decimal Arpu { get; set; }

    public bool StripeConfigurado { get; set; }
    public bool EsModoVivo { get; set; }
    public bool WebhookConfigurado { get; set; }

    public class PlanFila
    {
        public Membresia Plan { get; set; } = default!;
        public int Suscriptores { get; set; }
    }
}
