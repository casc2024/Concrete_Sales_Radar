using ConcreteSalesRadar.Models.Entities;

namespace ConcreteSalesRadar.Models.ViewModels;

/// <summary>
/// Pantalla de Pagos (admin): historial de transacciones Stripe + KPIs. Todos los indicadores
/// se calculan sobre datos reales de la tabla de pagos y del servicio de Stripe.
/// </summary>
public class PagosViewModel
{
    public List<Pago> Pagos { get; set; } = new();

    // KPIs (reales)
    public decimal IngresosMes { get; set; }
    public int TransaccionesHoy { get; set; }
    /// <summary>Pagados ÷ (pagados + cancelados). Null si no hay cobros concluidos.</summary>
    public int? TasaExito { get; set; }
    public int CobrosRechazados { get; set; }
    public DateTime? UltimoCobro { get; set; }
    public string Moneda { get; set; } = "USD";

    // Estado de la pasarela (real, desde IStripeService)
    public bool StripeConfigurado { get; set; }
    public bool EsModoVivo { get; set; }
    public bool WebhookConfigurado { get; set; }

    // Filtros
    public string? Buscar { get; set; }
    public string? Plan { get; set; }
    public string? Estado { get; set; }
    public List<string> Planes { get; set; } = new();
    public int TotalFiltrado { get; set; }
}
