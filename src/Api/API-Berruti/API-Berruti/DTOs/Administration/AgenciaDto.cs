using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;

namespace API_Berruti.DTOs.Administration;

public sealed class AgenciaEscrituraDto
{
    [Required, NombreDeAgencia]
    public string Nombre { get; init; } = string.Empty;
}

// Al menos un carácter visible y hasta 100 caracteres una vez recortados los espacios de los extremos.
public sealed class NombreDeAgenciaAttribute() : ValidationAttribute("El nombre necesita algún carácter visible y admite hasta 100 caracteres.")
{
    public override bool IsValid(object? value) =>
        value is string nombre && nombre.Trim() is { Length: <= 100 } recortado && recortado.EnumerateRunes().Any(EsVisible);

    // Rellenos que Unicode clasifica como letra o símbolo pero no dibujan nada.
    private static bool EsVisible(Rune caracter) => caracter.Value is not (0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0)
        && Rune.GetUnicodeCategory(caracter) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.SpaceSeparator
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);
}

public sealed record AgenciaDto(string Id, string Nombre);

public sealed class VincularAgenciaDto
{
    [Required, StringLength(36)]
    public string AgenciaId { get; init; } = string.Empty;
}

public sealed record VincularAgenciaRespuestaDto(UsuarioDirectorioDto Usuario, bool CambioRealizado);
