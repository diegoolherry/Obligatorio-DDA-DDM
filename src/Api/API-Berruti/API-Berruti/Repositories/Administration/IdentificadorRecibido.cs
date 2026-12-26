using System.Text;

namespace API_Berruti.Repositories.Administration;

// Las columnas de identificadores son ASCII: comparar otro texto hace fallar la consulta en MySQL. Un identificador así no
// existe, así que responde como cualquier desconocido (404).
public static class IdentificadorRecibido
{
    public static void Exigir(string identificador)
    {
        if (!Ascii.IsValid(identificador)) throw new KeyNotFoundException();
    }
}
