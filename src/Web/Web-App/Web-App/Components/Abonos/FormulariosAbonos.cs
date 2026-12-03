using System.ComponentModel.DataAnnotations;
using Web_App.Services.Abonos;

namespace Web_App.Components.Abonos;

// MVP-006-T3: modelos tipados de los formularios de abonos. Los límites copian los de la API (unidades 1–60,
// mes actual o futuro); la API sigue validando todo.
public sealed class FormularioAsignacion(TimeProvider reloj) : IValidatableObject
{
    [Required(ErrorMessage = "Ingresá el correo del pasajero."), StringLength(254, ErrorMessage = "El correo tiene hasta 254 caracteres.")]
    public string CorreoPasajero { get; set; } = string.Empty;
    [Required(ErrorMessage = "Elegí el origen.")] public string? OrigenId { get; set; }
    [Required(ErrorMessage = "Elegí el destino.")] public string? DestinoId { get; set; }
    [Required(ErrorMessage = "Elegí el mes.")] public string? Mes { get; set; }
    [Required(ErrorMessage = "Ingresá las unidades."), Range(1, 60, ErrorMessage = "Ingresá un entero entre 1 y 60.")]
    public int? Unidades { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (!string.IsNullOrEmpty(OrigenId) && OrigenId == DestinoId)
            yield return new("El origen y el destino deben ser distintos.", [nameof(DestinoId)]);
        if (!string.IsNullOrEmpty(Mes) && !MesesAbono.EsActualOFuturo(Mes, reloj))
            yield return new("Elegí el mes actual o uno futuro.", [nameof(Mes)]);
    }
}

public sealed class FormularioRenovacion(TimeProvider reloj, string mes, int unidades) : IValidatableObject
{
    [Required(ErrorMessage = "Elegí el mes.")] public string? Mes { get; set; } = mes;
    [Required(ErrorMessage = "Ingresá las unidades."), Range(1, 60, ErrorMessage = "Ingresá un entero entre 1 y 60.")]
    public int? Unidades { get; set; } = unidades;

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (!string.IsNullOrEmpty(Mes) && !MesesAbono.EsActualOFuturo(Mes, reloj))
            yield return new("Elegí el mes actual o uno futuro.", [nameof(Mes)]);
    }
}
