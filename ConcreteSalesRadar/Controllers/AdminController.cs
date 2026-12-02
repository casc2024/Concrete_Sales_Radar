using ConcreteSalesRadar.Data;
using ConcreteSalesRadar.Models.Entities;
using ConcreteSalesRadar.Models.ViewModels;
using ConcreteSalesRadar.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace ConcreteSalesRadar.Controllers;

[Authorize(Roles = Roles.Administrador)]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly IStringLocalizer<SharedResource> _loc;
    private readonly IStripeService _stripe;
    private readonly ILogger<AdminController> _logger;
    private readonly PasswordHasher<Usuario> _hasher = new();

    public AdminController(AppDbContext db, IStringLocalizer<SharedResource> loc,
        IStripeService stripe, ILogger<AdminController> logger)
    {
        _db = db;
        _loc = loc;
        _stripe = stripe;
        _logger = logger;
    }

    public IActionResult Index() => View();

    // ================= USUARIOS =================

    [HttpGet]
    public async Task<IActionResult> Usuarios(AdminUsuariosViewModel filtro)
    {
        var q = _db.Usuarios
            .Include(u => u.Rol)
            .Include(u => u.Membresia)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filtro.Buscar))
        {
            var b = filtro.Buscar.Trim();
            q = q.Where(u => EF.Functions.ILike(u.Nombre, $"%{b}%")
                || EF.Functions.ILike(u.Apellido, $"%{b}%")
                || EF.Functions.ILike(u.Correo, $"%{b}%"));
        }
        if (!string.IsNullOrWhiteSpace(filtro.Nombre))
            q = q.Where(u => EF.Functions.ILike(u.Nombre, $"%{filtro.Nombre.Trim()}%"));
        if (!string.IsNullOrWhiteSpace(filtro.Apellido))
            q = q.Where(u => EF.Functions.ILike(u.Apellido, $"%{filtro.Apellido.Trim()}%"));
        if (!string.IsNullOrWhiteSpace(filtro.Compania))
            q = q.Where(u => EF.Functions.ILike(u.Compania, $"%{filtro.Compania.Trim()}%"));
        if (!string.IsNullOrWhiteSpace(filtro.Plan))
            q = q.Where(u => u.Membresia != null && u.Membresia.Nombre == filtro.Plan);

        // El rango de fechas se compara en UTC (la columna es timestamptz).
        if (filtro.FechaDesde.HasValue)
        {
            var desde = DateTime.SpecifyKind(filtro.FechaDesde.Value.Date, DateTimeKind.Utc);
            q = q.Where(u => u.FechaRegistro >= desde);
        }
        if (filtro.FechaHasta.HasValue)
        {
            var hasta = DateTime.SpecifyKind(filtro.FechaHasta.Value.Date.AddDays(1), DateTimeKind.Utc);
            q = q.Where(u => u.FechaRegistro < hasta);
        }

        filtro.Usuarios = await q.OrderByDescending(u => u.FechaRegistro).ToListAsync();

        // --- KPIs reales (sobre TODOS los usuarios, no sobre el filtro) ---
        var todos = await _db.Usuarios.Include(u => u.Rol).Include(u => u.Membresia).AsNoTracking().ToListAsync();
        var ahora = DateTime.UtcNow;
        bool Activa(Usuario u) => u.MembresiaId != null && u.MembresiaPagada
            && (u.MembresiaFin == null || u.MembresiaFin >= ahora);
        bool EnRiesgo(Usuario u) => u.MembresiaId != null
            && (!u.MembresiaPagada || (u.MembresiaFin != null && u.MembresiaFin < ahora));

        filtro.TotalRegistrados = todos.Count;
        filtro.NuevosMes = todos.Count(u => u.FechaRegistro.Year == ahora.Year && u.FechaRegistro.Month == ahora.Month);
        filtro.SuscripcionesActivas = todos.Count(Activa);
        filtro.VencidasEnRiesgo = todos.Count(EnRiesgo);
        filtro.CorreoVerificadas = todos.Count(u => u.CorreoConfirmado);
        filtro.CorreoVerificadoPct = todos.Count == 0 ? 0 : (int)Math.Round(filtro.CorreoVerificadas * 100.0 / todos.Count);
        filtro.Admins = todos.Count(u => u.Rol != null && u.Rol.Nombre == Roles.Administrador);
        filtro.Operadores = todos.Count - filtro.Admins;
        filtro.PlanesActivos = todos.Where(Activa).Where(u => u.Membresia != null)
            .Select(u => u.Membresia!.Nombre).Distinct().OrderBy(x => x).ToList();
        filtro.Planes = todos.Where(u => u.Membresia != null)
            .Select(u => u.Membresia!.Nombre).Distinct().OrderBy(x => x).ToList();

        return View(filtro);
    }

    [HttpGet]
    public async Task<IActionResult> EditarUsuario(int id)
    {
        var usuario = await _db.Usuarios.FindAsync(id);
        if (usuario is null) return NotFound();
        await CargarCombosAsync();
        return View(usuario);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditarUsuario(Usuario modelo, string? nuevaPassword)
    {
        var usuario = await _db.Usuarios.FindAsync(modelo.Id);
        if (usuario is null) return NotFound();

        usuario.Nombre = modelo.Nombre;
        usuario.Apellido = modelo.Apellido;
        usuario.Compania = modelo.Compania;
        usuario.Telefono = modelo.Telefono;
        usuario.RolId = modelo.RolId;
        usuario.MembresiaId = modelo.MembresiaId;
        usuario.Activo = modelo.Activo;
        usuario.CorreoConfirmado = modelo.CorreoConfirmado;
        usuario.MembresiaPagada = modelo.MembresiaPagada;

        // Fechas de membresía: las columnas son timestamptz, así que se guardan en UTC.
        usuario.MembresiaInicio = ComoUtc(modelo.MembresiaInicio);
        usuario.MembresiaFin = ComoUtc(modelo.MembresiaFin);

        if (!string.IsNullOrWhiteSpace(nuevaPassword))
            usuario.PasswordHash = _hasher.HashPassword(usuario, nuevaPassword);

        await _db.SaveChangesAsync();
        TempData["Exito"] = _loc["Msg_UserUpdated"].Value;
        return RedirectToAction(nameof(Usuarios));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarUsuario(int id)
    {
        var usuario = await _db.Usuarios.FindAsync(id);
        if (usuario is not null)
        {
            _db.Usuarios.Remove(usuario);
            await _db.SaveChangesAsync();
            TempData["Exito"] = _loc["Msg_UserDeleted"].Value;
        }
        return RedirectToAction(nameof(Usuarios));
    }

    // ================= MEMBRESÍAS =================

    [HttpGet]
    public async Task<IActionResult> Membresias()
    {
        var planes = await _db.Membresias.OrderBy(m => m.Orden).ToListAsync();
        var usuarios = await _db.Usuarios.AsNoTracking().ToListAsync();
        var ahora = DateTime.UtcNow;

        bool Activa(Usuario u) =>
            u.MembresiaId != null && u.MembresiaPagada &&
            (u.MembresiaFin == null || u.MembresiaFin >= ahora);

        var activos = usuarios.Where(Activa).ToList();
        var porPlan = activos
            .Where(u => u.MembresiaId != null)
            .GroupBy(u => u.MembresiaId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var vm = new MembresiasAdminViewModel
        {
            Planes = planes
                .Select(p => new MembresiasAdminViewModel.PlanFila
                {
                    Plan = p,
                    Suscriptores = porPlan.TryGetValue(p.Id, out var n) ? n : 0
                })
                .ToList(),
            TotalPlanes = planes.Count,
            PlanesActivos = planes.Count(p => p.Activa),
            SuscripcionesTotales = activos.Count,
            StripeConfigurado = _stripe.EstaConfigurado,
            EsModoVivo = _stripe.PublishableKey?.StartsWith("pk_live") ?? false,
            WebhookConfigurado = !string.IsNullOrWhiteSpace(_stripe.WebhookSecret)
        };

        // MRR = suma de la cuota mensual de cada suscripción activa de pago.
        vm.Mrr = planes.Sum(p => (porPlan.TryGetValue(p.Id, out var n) ? n : 0) * p.PrecioMensual);
        vm.Arr = vm.Mrr * 12;
        vm.Arpu = vm.SuscripcionesTotales > 0 ? vm.Mrr / vm.SuscripcionesTotales : 0;

        // Plan más popular: por nº de suscriptores reales; si no hay, el marcado EsPopular.
        vm.PlanPopular = vm.Planes
            .OrderByDescending(f => f.Suscriptores)
            .Where(f => f.Suscriptores > 0)
            .Select(f => f.Plan.Nombre)
            .FirstOrDefault()
            ?? planes.FirstOrDefault(p => p.EsPopular)?.Nombre;

        return View(vm);
    }

    [HttpGet]
    public IActionResult CrearMembresia() => View("EditarMembresia", new Membresia());

    [HttpGet]
    public async Task<IActionResult> EditarMembresia(int id)
    {
        var plan = await _db.Membresias.FindAsync(id);
        if (plan is null) return NotFound();
        return View(plan);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GuardarMembresia(Membresia modelo, string[]? camposVisiblesSel)
    {
        if (!ModelState.IsValid)
            return View("EditarMembresia", modelo);

        // Solo claves válidas; CSV. Vacío = muestra todos (lo interpreta CamposProyecto.Conjunto).
        var campos = string.Join(",", (camposVisiblesSel ?? Array.Empty<string>())
            .Where(c => CamposProyecto.Claves.Contains(c, StringComparer.OrdinalIgnoreCase)));

        Membresia plan;
        if (modelo.Id == 0)
        {
            plan = modelo;
            plan.CamposVisibles = campos;
            _db.Membresias.Add(plan);
        }
        else
        {
            var existente = await _db.Membresias.FindAsync(modelo.Id);
            if (existente is null) return NotFound();
            existente.Nombre = modelo.Nombre;
            existente.Descripcion = modelo.Descripcion;
            existente.PrecioMensual = modelo.PrecioMensual;
            existente.MaxUsuarios = modelo.MaxUsuarios;
            existente.Caracteristicas = modelo.Caracteristicas;
            existente.EsPopular = modelo.EsPopular;
            existente.Activa = modelo.Activa;
            existente.Orden = modelo.Orden;
            existente.CamposVisibles = campos;
            plan = existente;
        }

        await _db.SaveChangesAsync();

        // Sincroniza el producto/precio en Stripe y guarda los ids (prod_xxx / price_xxx)
        // que hacen el match al cobrar. Si Stripe falla, el plan igual queda guardado.
        if (_stripe.EstaConfigurado)
        {
            try
            {
                var (productId, priceId) = await _stripe.SincronizarPlanAsync(plan);
                plan.StripeProductId = productId;
                plan.StripePriceId = priceId;
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al sincronizar el plan {Id} con Stripe", plan.Id);
                TempData["Error"] = _loc["Msg_PlanStripeError"].Value;
                return RedirectToAction(nameof(Membresias));
            }
        }

        TempData["Exito"] = _loc["Msg_PlanSaved"].Value;
        return RedirectToAction(nameof(Membresias));
    }

    // ================= PAGOS =================

    [HttpGet]
    public async Task<IActionResult> Pagos(PagosViewModel filtro)
    {
        var todos = await _db.Pagos
            .Include(p => p.Usuario)
            .Include(p => p.Membresia)
            .AsNoTracking()
            .ToListAsync();

        var ahora = DateTime.UtcNow;

        // --- KPIs reales (sobre TODO el histórico, no sobre el filtro de la tabla) ---
        filtro.IngresosMes = todos
            .Where(p => p.Estado == EstadoPago.Pagado && p.Fecha.Year == ahora.Year && p.Fecha.Month == ahora.Month)
            .Sum(p => p.Monto);
        filtro.TransaccionesHoy = todos.Count(p => p.Fecha.Date == ahora.Date);
        var pagados = todos.Count(p => p.Estado == EstadoPago.Pagado);
        var cancelados = todos.Count(p => p.Estado == EstadoPago.Cancelado);
        var concluidos = pagados + cancelados;
        filtro.TasaExito = concluidos == 0 ? null : (int)Math.Round(pagados * 100.0 / concluidos);
        filtro.CobrosRechazados = cancelados;
        filtro.UltimoCobro = todos.Where(p => p.Estado == EstadoPago.Pagado)
            .Select(p => (DateTime?)p.Fecha).DefaultIfEmpty(null).Max();
        filtro.Moneda = (todos.FirstOrDefault()?.Moneda ?? "usd").ToUpperInvariant();
        filtro.StripeConfigurado = _stripe.EstaConfigurado;
        filtro.EsModoVivo = _stripe.PublishableKey?.StartsWith("pk_live", StringComparison.OrdinalIgnoreCase) ?? false;
        filtro.WebhookConfigurado = !string.IsNullOrWhiteSpace(_stripe.WebhookSecret);
        filtro.Planes = todos.Where(p => p.Membresia != null)
            .Select(p => p.Membresia!.Nombre).Distinct().OrderBy(x => x).ToList();

        // --- Filtro de la tabla ---
        IEnumerable<Pago> q = todos;
        if (!string.IsNullOrWhiteSpace(filtro.Buscar))
        {
            var b = filtro.Buscar.Trim().ToLowerInvariant();
            q = q.Where(p => (p.Usuario?.Correo ?? "").ToLowerInvariant().Contains(b)
                || (p.Usuario?.NombreCompleto ?? "").ToLowerInvariant().Contains(b)
                || p.StripeSessionId.ToLowerInvariant().Contains(b));
        }
        if (!string.IsNullOrWhiteSpace(filtro.Plan))
            q = q.Where(p => p.Membresia != null && p.Membresia.Nombre == filtro.Plan);
        if (!string.IsNullOrWhiteSpace(filtro.Estado) && Enum.TryParse<EstadoPago>(filtro.Estado, out var est))
            q = q.Where(p => p.Estado == est);

        filtro.Pagos = q.OrderByDescending(p => p.Fecha).Take(200).ToList();
        filtro.TotalFiltrado = filtro.Pagos.Count;
        return View(filtro);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarMembresia(int id)
    {
        var plan = await _db.Membresias.FindAsync(id);
        if (plan is not null)
        {
            var enUso = await _db.Usuarios.AnyAsync(u => u.MembresiaId == id);
            if (enUso)
                TempData["Error"] = _loc["Msg_PlanInUse"].Value;
            else
            {
                _db.Membresias.Remove(plan);
                await _db.SaveChangesAsync();
                TempData["Exito"] = _loc["Msg_PlanDeleted"].Value;
            }
        }
        return RedirectToAction(nameof(Membresias));
    }

    /// <summary>Normaliza una fecha (de un input date) a UTC para columnas timestamptz.</summary>
    private static DateTime? ComoUtc(DateTime? fecha) =>
        fecha.HasValue ? DateTime.SpecifyKind(fecha.Value, DateTimeKind.Utc) : null;

    private async Task CargarCombosAsync()
    {
        ViewBag.Roles = await _db.Roles.OrderBy(r => r.Nombre)
            .Select(r => new SelectListItem { Value = r.Id.ToString(), Text = r.Nombre })
            .ToListAsync();
        ViewBag.Membresias = await _db.Membresias.OrderBy(m => m.Orden)
            .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Nombre })
            .ToListAsync();
    }
}
