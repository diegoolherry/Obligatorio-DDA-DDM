namespace API_Berruti.Models.Administration;

public sealed class Agencia
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Nombre { get; set; } = string.Empty;
}

// FIN-045-01: la clave primaria es el usuario, así la base admite a lo sumo una agencia por vendedor.
public sealed class VendedorAgencia
{
    public string UsuarioId { get; set; } = string.Empty;
    public string AgenciaId { get; set; } = string.Empty;
}
