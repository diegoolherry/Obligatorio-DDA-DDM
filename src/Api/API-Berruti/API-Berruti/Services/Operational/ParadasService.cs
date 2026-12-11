using API_Berruti.DTOs.Operational;
using API_Berruti.Models.Operational;
using API_Berruti.Repositories.Operational;

namespace API_Berruti.Services.Operational;

public class ParadasService(IParadasRepository repository) : IParadasService
{
    public async Task<IReadOnlyList<ParadaDto>> ListarAsync() => (await repository.ListarAsync()).Select(ToDto).ToArray();
    public async Task<ParadaDto> CrearAsync(ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        var parada = new Parada { Nombre = Normalizar(dto.Nombre) };
        (parada.Latitud, parada.Longitud) = Ubicacion(dto);
        await repository.AgregarAsync(parada);
        await repository.GuardarConAuditoriaAsync(actorIdentificadorPublico, fechaUtc, "crear", parada.Id, "Parada creada");
        return ToDto(parada);
    }
    public async Task<ParadaDto> ActualizarAsync(string id, ParadaDto dto, string actorIdentificadorPublico, DateTime fechaUtc)
    {
        var parada = await repository.BuscarAsync(id) ?? throw new KeyNotFoundException();
        var nombre = Normalizar(dto.Nombre);
        var (latitud, longitud) = Ubicacion(dto);
        parada.Nombre = nombre;
        (parada.Latitud, parada.Longitud) = (latitud, longitud);
        await repository.GuardarConAuditoriaAsync(actorIdentificadorPublico, fechaUtc, "actualizar", parada.Id, "Parada actualizada");
        return ToDto(parada);
    }
    public async Task EliminarAsync(string id)
    {
        var parada = await repository.BuscarAsync(id) ?? throw new KeyNotFoundException();
        await repository.EliminarAsync(parada);
        await repository.GuardarAsync();
    }
    private static string Normalizar(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) throw new ArgumentException("El nombre es obligatorio.");
        nombre = nombre.Trim();
        if (nombre.Length > 100) throw new ArgumentException("El nombre supera los 100 caracteres.");
        return nombre;
    }
    // FIN-021: valida antes de tocar la entidad, así un rechazo no deja cambios pendientes.
    private static (decimal, decimal) Ubicacion(ParadaDto dto) =>
        (Coordenada(dto.Latitud, "latitud", 90m), Coordenada(dto.Longitud, "longitud", 180m));
    private static decimal Coordenada(decimal? valor, string nombre, decimal limite)
    {
        if (valor == null) throw new ArgumentException($"La {nombre} es obligatoria.");
        if (valor < -limite || valor > limite) throw new ArgumentException($"La {nombre} debe estar entre {-limite} y {limite}.");
        if (decimal.Round(valor.Value, 6) != valor.Value) throw new ArgumentException($"La {nombre} admite hasta 6 decimales.");
        return valor.Value;
    }
    private static ParadaDto ToDto(Parada p) => new() { Id = p.Id, Nombre = p.Nombre, Latitud = p.Latitud, Longitud = p.Longitud };
}
