namespace Web_App.Models.Administration;

public sealed record ValidacionConsultaAdministrativaDto(
    string CobradorIdentificadorPublico,
    DateTime CreadaUtc,
    string Tipo,
    string Resultado,
    int? SaldoInicial,
    int? SaldoRestante);
