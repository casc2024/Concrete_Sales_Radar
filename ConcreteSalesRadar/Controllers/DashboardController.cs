using System.Security.Claims;
using ClosedXML.Excel;
using ConcreteSalesRadar.Data;
using ConcreteSalesRadar.Models.Entities;
using ConcreteSalesRadar.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace ConcreteSalesRadar.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly AppDbContext _db;
    private readonly IStringLocalizer<SharedResource> _loc;

    public DashboardController(AppDbContext db, IStringLocalizer<SharedResource> loc)
    {
        _db = db;
        _loc = loc;
    }

    [HttpGet]
    public Task<IActionResult> Index(DashboardViewModel filtro) => ArmarVistaAsync(filtro);

    /// <summary>
    /// "Empresas buscando concreto": mismo tablero, pre-filtrado a contratistas/empresas con
    /// contacto y obra disponible en proceso de permisos (ver <see cref="EstaBuscandoConcreto"/>).
    /// </summary>
    [HttpGet]
    public Task<IActionResult> BuscandoConcreto(DashboardViewModel filtro)
    {
        filtro.SoloBuscandoConcreto = true;
        return ArmarVistaAsync(filtro);
    }

    private async Task<IActionResult> ArmarVistaAsync(DashboardViewModel filtro)
    {
        // Conjunto con todos los filtros EXCEPTO la categoría: alimenta el pipeline, para que
        // sus barras sigan mostrando todas las categorías (y se pueda cambiar de una a otra).
        var listaSinCategoria = await ObtenerProyectosFiltradosAsync(filtro, aplicarCategoria: false);

        // Volumen (yardas) por categoría + % del total: barras del pipeline (siempre completas).
        var totalYdPipeline = Math.Max(1, listaSinCategoria.Sum(p => p.Yardas));
        filtro.PorCategoriaYardas = listaSinCategoria.GroupBy(p => p.Categoria ?? CategoriaObra.SinClasificar)
            .Select(g => { var y = g.Sum(p => p.Yardas); return (Categoria: g.Key, Yardas: y, Pct: (int)Math.Round(y * 100.0 / totalYdPipeline)); })
            .OrderByDescending(x => x.Yardas).Take(6).ToList();

        // Al elegir una categoría en el pipeline, la tabla y los KPIs se acotan a esa categoría.
        var lista = string.IsNullOrWhiteSpace(filtro.Categoria)
            ? listaSinCategoria
            : listaSinCategoria.Where(p => (p.Categoria ?? CategoriaObra.SinClasificar) == filtro.Categoria).ToList();

        // KPIs y agregados sobre el conjunto (acotado a la categoría si hay una seleccionada).
        filtro.TotalObras = lista.Count;
        filtro.PresupuestoTotal = lista.Sum(p => p.Presupuesto);
        filtro.YardasTotal = lista.Sum(p => p.Yardas);
        filtro.Calientes = lista.Count(p => p.Prioridad >= 75);
        filtro.ConContacto = lista.Count(TieneContacto);
        filtro.PorTipo = lista.GroupBy(p => p.Tipo ?? "-")
            .Select(g => (Tipo: g.Key, Cantidad: g.Count()))
            .OrderByDescending(x => x.Cantidad).ToList();
        filtro.PorCategoria = lista.GroupBy(p => p.Categoria ?? CategoriaObra.SinClasificar)
            .Select(g => (Categoria: g.Key, Cantidad: g.Count()))
            .OrderByDescending(x => x.Cantidad).ToList();
        filtro.NuevasHoy = lista.Count(p => p.FechaCreacion.Date == DateTime.UtcNow.Date);
        filtro.PrioridadAlta = lista.Count(p => p.Prioridad >= 75);
        filtro.PrioridadMedia = lista.Count(p => p.Prioridad is >= 50 and < 75);
        filtro.PrioridadBaja = lista.Count(p => p.Prioridad < 50);

        // Paginación (10 por página) solo para la tabla.
        filtro.TotalRegistros = lista.Count;
        filtro.TotalPaginas = Math.Max(1, (int)Math.Ceiling(lista.Count / (double)DashboardViewModel.TamanoPagina));
        filtro.Pagina = Math.Clamp(filtro.Pagina <= 0 ? 1 : filtro.Pagina, 1, filtro.TotalPaginas);
        filtro.Proyectos = lista
            .Skip((filtro.Pagina - 1) * DashboardViewModel.TamanoPagina)
            .Take(DashboardViewModel.TamanoPagina)
            .ToList();

        // Búsqueda/paginación por AJAX: se devuelve solo el fragmento de resultados
        // (KPIs + pipeline + tabla), sin el layout completo ni el resto de la página —
        // evita el "salto arriba" de una navegación normal y reduce el payload transferido.
        if (string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.Ordinal))
            return PartialView("_ResultadosDashboard", filtro);

        return View("Index", filtro);
    }

    /// <summary>Exporta a Excel TODOS los campos de la tabla, respetando los filtros activos.
    /// Solo administrador (no está sujeto al límite de campos por membresía).</summary>
    [HttpGet]
    [Authorize(Roles = Roles.Administrador)]
    public async Task<IActionResult> ExportarExcel(DashboardViewModel filtro)
    {
        var lista = await ObtenerProyectosFiltradosAsync(filtro);

        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add("Proyectos");

        string[] encabezados =
        {
            "Id", "Prioridad (Oportunidad)", "Confidence Score", "Dirección", "Proyecto", "Tipo",
            "Fecha Inicio", "Presupuesto", "Yardas", "Yardas Reportadas", "Empresa Contacto",
            "Contratista", "Nombre Contacto", "Email", "Teléfono Directo", "Teléfono Empresa", "Fuente",
            "Estado de Verificación", "Última Verificación", "Nota", "Clave Externa",
            "Generado por IA", "Número de Vistas", "Usuario Id", "Fecha Creación"
        };
        for (var i = 0; i < encabezados.Length; i++) hoja.Cell(1, i + 1).Value = encabezados[i];

        var fila = 2;
        foreach (var p in lista)
        {
            var c = 1;
            hoja.Cell(fila, c++).Value = p.Id;
            hoja.Cell(fila, c++).Value = p.Prioridad;
            hoja.Cell(fila, c++).Value = p.ConfidenceScore;
            hoja.Cell(fila, c++).Value = p.Direccion ?? "";
            hoja.Cell(fila, c++).Value = p.NombreProyecto;
            hoja.Cell(fila, c++).Value = p.Tipo ?? "";
            if (p.FechaInicio.HasValue) hoja.Cell(fila, c).Value = p.FechaInicio.Value; else hoja.Cell(fila, c).Value = "";
            c++;
            hoja.Cell(fila, c++).Value = p.Presupuesto;
            hoja.Cell(fila, c++).Value = p.Yardas;
            hoja.Cell(fila, c++).Value = p.YardasReportadas ? "Sí" : "No (estimada)";
            hoja.Cell(fila, c++).Value = p.EmpresaContacto ?? "";
            hoja.Cell(fila, c++).Value = p.Contratista ?? "";
            hoja.Cell(fila, c++).Value = p.NombreContacto ?? "";
            hoja.Cell(fila, c++).Value = p.Email ?? "";
            hoja.Cell(fila, c++).Value = p.Telefono ?? "";
            hoja.Cell(fila, c++).Value = p.TelefonoEmpresa ?? "";
            hoja.Cell(fila, c++).Value = p.Fuente ?? "";
            hoja.Cell(fila, c++).Value = p.EstadoVerificacion;
            hoja.Cell(fila, c++).Value = p.UltimaVerificacion;
            hoja.Cell(fila, c++).Value = p.Nota ?? "";
            hoja.Cell(fila, c++).Value = p.ClaveExterna ?? "";
            hoja.Cell(fila, c++).Value = p.GeneradoPorIa ? "Sí" : "No";
            hoja.Cell(fila, c++).Value = p.NumeroVistas;
            if (p.UsuarioId.HasValue) hoja.Cell(fila, c).Value = p.UsuarioId.Value; else hoja.Cell(fila, c).Value = "";
            c++;
            hoja.Cell(fila, c++).Value = p.FechaCreacion;
            fila++;
        }

        var encabezadoRango = hoja.Range(1, 1, 1, encabezados.Length);
        encabezadoRango.Style.Font.Bold = true;
        encabezadoRango.Style.Fill.BackgroundColor = XLColor.FromArgb(0x21, 0x2E, 0x4A);
        encabezadoRango.Style.Font.FontColor = XLColor.White;
        hoja.SheetView.FreezeRows(1);
        hoja.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        libro.SaveAs(stream);
        stream.Position = 0;

        var nombreArchivo = $"proyectos_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx";
        return File(stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombreArchivo);
    }

    // ---------------- Detalle (solo consulta) + conteo de vistas ----------------

    [HttpGet]
    public async Task<IActionResult> Detalle(int id)
    {
        var proyecto = await _db.Proyectos.FindAsync(id);
        if (proyecto is null) return NotFound();

        var esAdmin = User.IsInRole(Roles.Administrador);

        // Misma regla de exhibición: un cliente no ve proyectos incompletos.
        if (!esAdmin && (string.IsNullOrWhiteSpace(proyecto.Fuente)
            || string.IsNullOrWhiteSpace(proyecto.EstadoVerificacion)
            || proyecto.UltimaVerificacion.Year <= 1))
            return NotFound();

        // Registrar la vista: ÚNICA por usuario (abrir N veces = 1 vista). El índice único
        // (ProyectoId, UsuarioId) lo garantiza; el contador solo sube en la primera vez.
        if (UsuarioActualId() is int usuarioId)
        {
            var yaVista = await _db.VistasProyecto
                .AnyAsync(v => v.ProyectoId == id && v.UsuarioId == usuarioId);
            if (!yaVista)
            {
                _db.VistasProyecto.Add(new VistaProyecto
                {
                    ProyectoId = id,
                    UsuarioId = usuarioId,
                    FechaVista = DateTime.UtcNow
                });
                proyecto.NumeroVistas += 1;
                try { await _db.SaveChangesAsync(); }
                catch (DbUpdateException) { /* carrera: otra pestaña la registró primero */ }
            }
        }

        // Campos visibles según la membresía del usuario (el admin ve todos).
        HashSet<string> campos;
        if (esAdmin)
            campos = new HashSet<string>(CamposProyecto.Claves, StringComparer.OrdinalIgnoreCase);
        else
        {
            var uid = UsuarioActualId() ?? 0;
            var csv = await _db.Usuarios.Where(u => u.Id == uid)
                .Select(u => u.Membresia != null ? u.Membresia.CamposVisibles : null)
                .FirstOrDefaultAsync();
            campos = CamposProyecto.Conjunto(csv);
        }

        return View(new ProyectoDetalleViewModel { Proyecto = proyecto, CamposVisibles = campos });
    }

    // ---------------- Gestión (solo administrador) ----------------

    [HttpGet]
    [Authorize(Roles = Roles.Administrador)]
    public IActionResult Crear() => View("Editar", new Proyecto { Prioridad = 75 });

    [HttpGet]
    [Authorize(Roles = Roles.Administrador)]
    public async Task<IActionResult> Editar(int id)
    {
        var proyecto = await _db.Proyectos.FindAsync(id);
        if (proyecto is null) return NotFound();
        return View(proyecto);
    }

    [HttpPost]
    [Authorize(Roles = Roles.Administrador)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Guardar(Proyecto modelo)
    {
        if (!ModelState.IsValid)
            return View("Editar", modelo);

        if (modelo.Id == 0)
        {
            modelo.FechaCreacion = DateTime.UtcNow;
            modelo.UsuarioId = UsuarioActualId();
            _db.Proyectos.Add(modelo);
        }
        else
        {
            var existente = await _db.Proyectos.FindAsync(modelo.Id);
            if (existente is null) return NotFound();

            existente.Direccion = modelo.Direccion;
            existente.NombreProyecto = modelo.NombreProyecto;
            existente.Tipo = modelo.Tipo;
            existente.FechaInicio = modelo.FechaInicio;
            existente.Presupuesto = modelo.Presupuesto;
            existente.Yardas = modelo.Yardas;
            existente.EmpresaContacto = modelo.EmpresaContacto;
            existente.Contratista = modelo.Contratista;
            existente.NombreContacto = modelo.NombreContacto;
            existente.Email = modelo.Email;
            existente.Telefono = modelo.Telefono;
            existente.TelefonoEmpresa = modelo.TelefonoEmpresa;
            existente.Fuente = modelo.Fuente;
            existente.Prioridad = modelo.Prioridad;
            existente.Nota = modelo.Nota;
        }

        await _db.SaveChangesAsync();
        TempData["Exito"] = _loc["Msg_ProjectSaved"].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Administrador)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Eliminar(int id)
    {
        var proyecto = await _db.Proyectos.FindAsync(id);
        if (proyecto is not null)
        {
            _db.Proyectos.Remove(proyecto);
            await _db.SaveChangesAsync();
            TempData["Exito"] = _loc["Msg_ProjectDeleted"].Value;
        }
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Helpers ----------------

    /// <summary>
    /// Aplica las reglas de exhibición, de membresía (campos visibles) y todos los filtros de
    /// búsqueda sobre los proyectos; devuelve la lista completa filtrada y ordenada (sin
    /// paginar). Compartido por Index (pagina) y ExportarExcel (exporta todo el resultado).
    /// </summary>
    private async Task<List<Proyecto>> ObtenerProyectosFiltradosAsync(DashboardViewModel filtro, bool aplicarCategoria = true)
    {
        var proyectos = await _db.Proyectos.AsNoTracking().ToListAsync();

        IEnumerable<Proyecto> q = proyectos;

        var esAdmin = User.IsInRole(Roles.Administrador);

        // Regla de negocio (exhibición obligatoria): a un CLIENTE no se le muestra ningún
        // proyecto sin Fuente, Estado de verificación y Última verificación. El administrador
        // sí ve todo para poder completarlo/gestionarlo.
        if (!esAdmin)
            q = q.Where(p => !string.IsNullOrWhiteSpace(p.Fuente)
                && !string.IsNullOrWhiteSpace(p.EstadoVerificacion)
                && p.UltimaVerificacion.Year > 1);

        // Campos visibles según la membresía del usuario (el admin ve todos).
        if (esAdmin)
            filtro.CamposVisibles = new HashSet<string>(CamposProyecto.Claves, StringComparer.OrdinalIgnoreCase);
        else
        {
            var uid = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
            var csv = await _db.Usuarios.Where(u => u.Id == uid)
                .Select(u => u.Membresia != null ? u.Membresia.CamposVisibles : null)
                .FirstOrDefaultAsync();
            filtro.CamposVisibles = CamposProyecto.Conjunto(csv);
        }

        // Búsqueda por ubicación (área / ciudad / ZIP / sitio): empareja contra la dirección.
        // Se tokeniza para que "Farmers Branch", "75234" o "Dallas, TX" funcionen por separado
        // (deben aparecer TODOS los términos en la dirección).
        if (!string.IsNullOrWhiteSpace(filtro.Zona))
        {
            var tokens = filtro.Zona.ToLowerInvariant()
                .Split(new[] { ',', '/', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 2)
                .ToArray();
            if (tokens.Length > 0)
                q = q.Where(p =>
                {
                    var dir = (p.Direccion ?? string.Empty).ToLowerInvariant();
                    return tokens.All(t => dir.Contains(t));
                });
        }

        if (!string.IsNullOrWhiteSpace(filtro.Busqueda))
        {
            var b = filtro.Busqueda.Trim().ToLowerInvariant();
            q = q.Where(p => string.Join(' ',
                p.Direccion, p.NombreProyecto, p.EmpresaContacto, p.NombreContacto,
                p.Email, p.Telefono, p.TelefonoEmpresa, p.Nota).ToLowerInvariant().Contains(b));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Tipo))
            q = q.Where(p => p.Tipo == filtro.Tipo);

        // Categoría de obra (clic en una barra del pipeline): filtra la tabla a esa categoría.
        if (aplicarCategoria && !string.IsNullOrWhiteSpace(filtro.Categoria))
            q = q.Where(p => (p.Categoria ?? CategoriaObra.SinClasificar) == filtro.Categoria);

        if (filtro.PresupuestoMin > 0)
            q = q.Where(p => p.Presupuesto >= filtro.PresupuestoMin);

        if (!string.IsNullOrWhiteSpace(filtro.Antiguedad))
            q = q.Where(p => BucketAntiguedad(p.FechaInicio) == filtro.Antiguedad);

        if (!string.IsNullOrWhiteSpace(filtro.Contacto))
        {
            var quiereContacto = filtro.Contacto == "yes";
            q = q.Where(p => TieneContacto(p) == quiereContacto);
        }

        // Modo "empresas buscando concreto": contratistas/empresas con canal de contacto
        // (teléfono o email), obra aún disponible (fecha de inicio presente y no vencida) y en
        // fase temprana (previa/en permisos). Son los prospectos a los que se les vende HOY.
        if (filtro.SoloBuscandoConcreto)
            q = q.Where(EstaBuscandoConcreto);

        // Orden: lo MÁS RECIENTE primero (fecha de alta); a igualdad, mayor prioridad.
        return q.OrderByDescending(p => p.FechaCreacion)
                .ThenByDescending(p => p.Prioridad)
                .ToList();
    }

    /// <summary>
    /// Empresa contratista "buscando concreto": tiene a quién llamar (teléfono o email) y una
    /// empresa/contratista identificado, con obra aún disponible — fecha de inicio presente y
    /// no vencida hace más de 30 días (próxima, no iniciada o recién iniciada / en permisos).
    /// </summary>
    public static bool EstaBuscandoConcreto(Proyecto p)
    {
        var tieneCanal = !string.IsNullOrWhiteSpace(p.Telefono)
            || !string.IsNullOrWhiteSpace(p.TelefonoEmpresa)
            || !string.IsNullOrWhiteSpace(p.Email);
        var tieneEmpresa = !string.IsNullOrWhiteSpace(p.EmpresaContacto)
            || !string.IsNullOrWhiteSpace(p.Contratista);
        var disponible = p.FechaInicio.HasValue
            && p.FechaInicio.Value.Date >= DateTime.Today.AddDays(-30);
        return tieneCanal && tieneEmpresa && disponible;
    }

    private int? UsuarioActualId()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(id, out var v) ? v : null;
    }

    public static bool TieneContacto(Proyecto p) =>
        !string.IsNullOrWhiteSpace(p.Telefono) || !string.IsNullOrWhiteSpace(p.TelefonoEmpresa) ||
        !string.IsNullOrWhiteSpace(p.Email) || !string.IsNullOrWhiteSpace(p.NombreContacto) ||
        !string.IsNullOrWhiteSpace(p.EmpresaContacto);

    public static string BucketAntiguedad(DateTime? fecha)
    {
        if (fecha is null) return "";
        var meses = MesesDesde(fecha.Value);
        if (meses < 0) return "new";
        if (meses <= 3) return "new";
        if (meses <= 12) return "active";
        return "mature";
    }

    public static int MesesDesde(DateTime fecha)
    {
        var hoy = DateTime.UtcNow;
        return (hoy.Year - fecha.Year) * 12 + (hoy.Month - fecha.Month);
    }
}
