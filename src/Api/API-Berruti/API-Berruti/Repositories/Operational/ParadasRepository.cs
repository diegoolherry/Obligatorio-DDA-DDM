using API_Berruti.Data;
using API_Berruti.Models.Administration;
using API_Berruti.Models.Operational;
using Microsoft.EntityFrameworkCore;

namespace API_Berruti.Repositories.Operational;

public class ParadasRepository(BerrutiDbContext contexto) : IParadasRepository
{
    public Task<List<Parada>> ListarAsync() => contexto.Paradas.AsNoTracking().OrderBy(p => p.Nombre).ToListAsync();
    public Task<Parada?> BuscarAsync(string id) => contexto.Paradas.FirstOrDefaultAsync(p => p.Id == id);
    public async Task AgregarAsync(Parada parada) => await contexto.Paradas.AddAsync(parada);
    public Task GuardarAsync() => contexto.SaveChangesAsync();
    public async Task GuardarConAuditoriaAsync(string actorPublico, DateTime fechaUtc, string accion, string objetivo, string detalle)
    {
        var actorId = await contexto.Usuarios.AsNoTracking()
            .Where(usuario => usuario.IdentificadorPublico == actorPublico)
            .Select(usuario => usuario.Identificador)
            .SingleOrDefaultAsync();
        if (actorId is null) throw new KeyNotFoundException("No se encontró la identidad administrativa.");
        contexto.AuditoriasAdministrativas.Add(new AuditoriaAdministrativa
        {
            ActorUsuarioId = actorId,
            FechaUtc = DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc),
            Accion = accion,
            Recurso = "parada",
            IdentificadorPublicoObjetivo = objetivo,
            DetalleSeguro = detalle
        });
        await contexto.SaveChangesAsync();
    }
    public Task EliminarAsync(Parada parada) { contexto.Paradas.Remove(parada); return Task.CompletedTask; }
}
