namespace Web_App.Models.Purchase;

public sealed class CreacionIntentoPendiente
{
    public CreacionIntentoPendiente(Guid claveCreacion, IEnumerable<SeleccionTramoCompraDto> tramos)
    {
        if (claveCreacion == Guid.Empty) throw new ArgumentException("La clave de creación es obligatoria.", nameof(claveCreacion));
        ClaveCreacion = claveCreacion;
        Tramos = tramos.Select(tramo => new SeleccionTramoCompraDto
        {
            Orden = tramo.Orden,
            ServicioId = tramo.ServicioId,
            NumeroAsiento = tramo.NumeroAsiento
        }).ToArray();
    }

    public Guid ClaveCreacion { get; }
    public IReadOnlyList<SeleccionTramoCompraDto> Tramos { get; }
}
