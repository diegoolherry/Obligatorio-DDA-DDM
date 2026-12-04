namespace API_Berruti.Repositories.Location;

public static class PaginacionServicios
{
    // Filas a saltar para la página dada. (pagina - 1) * tamano se calcula en long: con una página enorme el producto en int
    // desbordaría y devolvería filas de otra página. Si el salto alcanza o supera el total, la página no tiene filas
    // (y tampoco cabe en int, por lo que no hace falta convertirlo): se devuelve null y el llamador omite la consulta de filas.
    public static int? Saltar(int pagina, int tamano, int total)
    {
        var salto = (long)(pagina - 1) * tamano;
        return salto >= total ? null : (int)salto;
    }
}
