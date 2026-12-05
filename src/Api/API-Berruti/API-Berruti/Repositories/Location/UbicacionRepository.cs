using API_Berruti.Data;
using API_Berruti.DTOs.Location;
using API_Berruti.Models.Location;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Location;

public class UbicacionRepository(BerrutiDbContext contexto) : IUbicacionRepository
{
    public Task<string?> BuscarUsuarioIdPorPublicoAsync(string identificadorPublico) =>
        contexto.Usuarios.AsNoTracking().Where(u => u.IdentificadorPublico == identificadorPublico && u.Activo)
            .Select(u => u.Identificador).FirstOrDefaultAsync();

    public Task<ServicioUbicacionDto?> BuscarServicioAsync(string servicioId) =>
        Servicios().FirstOrDefaultAsync(s => s.Id == servicioId);

    public Task<PaginaServiciosUbicacionDto> ListarServiciosAsync(DateTime desde, DateTime hasta, int pagina, int tamano) =>
        PaginarAsync(Servicios(), desde, hasta, pagina, tamano);

    public Task<PaginaServiciosUbicacionDto> ListarServiciosAsignadosAsync(string usuarioId, DateTime desde, DateTime hasta, int pagina, int tamano)
    {
        var asignados = Asignados(usuarioId);
        return PaginarAsync(Servicios().Where(s => asignados.Contains(s.Id)), desde, hasta, pagina, tamano);
    }

    public async Task<DateTime?> BuscarProximaSalidaAsync(DateTime desde, string? usuarioId)
    {
        var servicios = contexto.Servicios.AsNoTracking().Where(s => s.Salida >= desde);
        if (usuarioId != null)
        {
            var asignados = Asignados(usuarioId);
            servicios = servicios.Where(s => asignados.Contains(s.Id));
        }
        return await servicios.OrderBy(s => s.Salida).Select(s => (DateTime?)s.Salida).FirstOrDefaultAsync();
    }

    private static async Task<PaginaServiciosUbicacionDto> PaginarAsync(IQueryable<ServicioUbicacionDto> fuente, DateTime desde, DateTime hasta, int pagina, int tamano)
    {
        var delRango = fuente.SalenEntre(desde, hasta);
        var total = await delRango.CountAsync();
        var salto = PaginacionServicios.Saltar(pagina, tamano, total);
        var items = salto is null ? [] : await delRango.Skip(salto.Value).Take(tamano).ToListAsync();
        return new PaginaServiciosUbicacionDto { Items = items, Total = total, Pagina = pagina, Tamano = tamano };
    }

    public Task<bool> EstaAsignadoAsync(string usuarioId, string servicioId) =>
        contexto.AsignacionesCobrador.AnyAsync(a => a.UsuarioId == usuarioId && a.ServicioId == servicioId);

    public Task<PosicionRecibida?> BuscarUltimaPosicionAsync(string servicioId) =>
        contexto.PosicionesRecibidas.AsNoTracking().Where(p => p.ServicioId == servicioId)
            .OrderByDescending(p => p.RecibidaUtc).FirstOrDefaultAsync();

    public async Task AgregarPosicionAsync(PosicionRecibida posicion) => await contexto.PosicionesRecibidas.AddAsync(posicion);

    public Task GuardarAsync() => contexto.SaveChangesAsync();

    private IQueryable<string> Asignados(string usuarioId) =>
        contexto.AsignacionesCobrador.Where(a => a.UsuarioId == usuarioId).Select(a => a.ServicioId);

    private IQueryable<ServicioUbicacionDto> Servicios() =>
        from s in contexto.Servicios.AsNoTracking()
        join t in contexto.Tramos on s.TramoId equals t.Id
        join o in contexto.Paradas on t.OrigenId equals o.Id
        join d in contexto.Paradas on t.DestinoId equals d.Id
        select new ServicioUbicacionDto { Id = s.Id, Origen = o.Nombre, Destino = d.Nombre, Salida = s.Salida, Llegada = s.Llegada };
}
