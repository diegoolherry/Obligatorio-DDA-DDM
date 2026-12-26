namespace API_Berruti.Models.Operational;

public enum CanalVenta { Web, Mostrador }

public class IntentoCompra
{
    public string Id { get; set; } = string.Empty;
    // Nulo solo en una venta de mostrador, que no tiene cuenta compradora (ck_intento_compra_canal).
    public string? UsuarioId { get; set; }
    public CanalVenta Canal { get; set; } = CanalVenta.Web;
    public DateTime CreadoUtc { get; set; }
    public DateTime HoldVenceUtc { get; set; }
    public Guid? ClaveCreacion { get; set; }
}
