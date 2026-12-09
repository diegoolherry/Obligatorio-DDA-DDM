using System.Text.Json;
using System.Text.Json.Serialization;
using API_Berruti.DTOs.Administration;
using API_Berruti.DTOs.Operational;
using API_Berruti.Repositories.Administration;

namespace API_Berruti.Services.Administration;

public sealed class ValidacionesAdministracionService(IValidacionesAdministracionRepository repositorio)
    : IValidacionesAdministracionService
{
    private const string NoDisponible = "No disponible";
    private static readonly JsonSerializerOptions OpcionesJson = CrearOpcionesJson();

    public async Task<IReadOnlyList<ValidacionConsultaAdministrativaDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var registros = await repositorio.ListarAsync(cancellationToken);
        return registros.Select(Mapear).ToList();
    }

    private static ValidacionConsultaAdministrativaDto Mapear(ValidacionAdministrativaRegistro registro)
    {
        var resultado = LeerResultado(registro.RespuestaJson);
        return new(registro.CobradorIdentificadorPublico, registro.CreadaUtc,
            resultado.Tipo, resultado.Estado, resultado.SaldoInicial, resultado.SaldoRestante);
    }

    private static ResultadoLeido LeerResultado(string json)
    {
        try
        {
            using var documento = JsonDocument.Parse(json);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || !TieneTexto(raiz, "tipo"))
                return ResultadoLeido.NoDisponibleResultado;

            var respuesta = JsonSerializer.Deserialize<ResultadoValidacionTicketDto>(json, OpcionesJson);
            if (respuesta is null) return ResultadoLeido.NoDisponibleResultado;

            return respuesta.Tipo switch
            {
                TipoCodigoValidado.Ticket => LeerTicket(respuesta),
                TipoCodigoValidado.Abono => LeerAbono(raiz, respuesta),
                _ => ResultadoLeido.NoDisponibleResultado
            };
        }
        catch (JsonException)
        {
            return ResultadoLeido.NoDisponibleResultado;
        }
    }

    private static ResultadoLeido LeerTicket(ResultadoValidacionTicketDto respuesta)
    {
        if (respuesta.Resultado is not { } estado
            || ((estado is ResultadoValidacion.Valido or ResultadoValidacion.YaUtilizado)
                && (string.IsNullOrWhiteSpace(respuesta.Ticket?.TicketId) || respuesta.UsadoUtc is null)))
            return ResultadoLeido.NoDisponibleResultado;

        var etiqueta = estado switch
        {
            ResultadoValidacion.Valido => "Válido",
            ResultadoValidacion.YaUtilizado => "Ya utilizado",
            ResultadoValidacion.Vencido => "Vencido",
            ResultadoValidacion.TramoIncorrecto => "Tramo incorrecto",
            ResultadoValidacion.CodigoInexistente => "Código inexistente",
            _ => NoDisponible
        };
        return etiqueta == NoDisponible ? ResultadoLeido.NoDisponibleResultado : new("Ticket", etiqueta, null, null);
    }

    private static ResultadoLeido LeerAbono(JsonElement raiz, ResultadoValidacionTicketDto respuesta)
    {
        if (!raiz.TryGetProperty("abono", out var datosAbono)
            || datosAbono.ValueKind != JsonValueKind.Object
            || !TieneTexto(datosAbono, "resultado")
            || !TieneNumero(datosAbono, "iniciales")
            || !TieneNumero(datosAbono, "saldo")
            || respuesta.Abono is not { } abono
            || string.IsNullOrWhiteSpace(abono.AbonoId)
            || abono.Iniciales < 1 || abono.Saldo < 0 || abono.Saldo > abono.Iniciales)
            return ResultadoLeido.NoDisponibleResultado;

        var etiqueta = abono.Resultado switch
        {
            ResultadoValidacionAbono.Valido when abono.Saldo < abono.Iniciales => "Válido",
            ResultadoValidacionAbono.SinSaldo when abono.Saldo == 0 => "Sin saldo",
            ResultadoValidacionAbono.Vencido => "Vencido",
            ResultadoValidacionAbono.NoVigente => "No vigente",
            ResultadoValidacionAbono.Suspendido => "Suspendido",
            ResultadoValidacionAbono.TramoIncorrecto => "Tramo incorrecto",
            _ => NoDisponible
        };
        return etiqueta == NoDisponible
            ? ResultadoLeido.NoDisponibleResultado
            : new("Abono", etiqueta, abono.Iniciales, abono.Saldo);
    }

    private static bool TieneTexto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor)
        && valor.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(valor.GetString());

    private static bool TieneNumero(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.Number;

    private static JsonSerializerOptions CrearOpcionesJson()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return opciones;
    }

    private sealed record ResultadoLeido(string Tipo, string Estado, int? SaldoInicial, int? SaldoRestante)
    {
        public static ResultadoLeido NoDisponibleResultado { get; } = new(NoDisponible, NoDisponible, null, null);
    }
}
