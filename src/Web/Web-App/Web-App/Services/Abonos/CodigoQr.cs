using System.Text;

namespace Web_App.Services.Abonos;

// Codificador QR mínimo (ISO/IEC 18004), solo lo que necesita el abono: modo byte, nivel de corrección L, versiones 1 a 10.
// Decisión MVP-006-T3: la Web no tenía ningún generador de QR y el proyecto no suma dependencias por un concepto pequeño;
// el código opaco del abono es un texto de 64 caracteres, así que alcanza con este codificador (versión 4). Es una
// adaptación del algoritmo público de Project Nayuki (licencia MIT) reducida a este caso.
public sealed class CodigoQr
{
    private const int VersionMaxima = 10;
    // Códigos de corrección por bloque y cantidad de bloques, nivel L, versiones 1..10 (tabla 9 de la norma).
    private static readonly int[] CorreccionPorBloque = [7, 10, 15, 20, 26, 18, 20, 24, 30, 18];
    private static readonly int[] Bloques = [1, 1, 1, 1, 1, 2, 2, 2, 2, 4];

    private readonly bool[,] _modulos;
    private readonly bool[,] _funcion;

    public int Version { get; }
    public int Tamano { get; }
    public int Mascara { get; private set; }

    public bool this[int x, int y] => x >= 0 && x < Tamano && y >= 0 && y < Tamano && _modulos[y, x];

    private CodigoQr(int version, byte[] datos)
    {
        Version = version;
        Tamano = version * 4 + 17;
        _modulos = new bool[Tamano, Tamano];
        _funcion = new bool[Tamano, Tamano];
        DibujarFuncion();
        ColocarDatos(AgregarCorreccion(datos));
        Mascara = ElegirMascara();
    }

    // Lanza ArgumentException si el texto no entra en la versión 10 (271 bytes).
    public static CodigoQr Codificar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var bytes = Encoding.UTF8.GetBytes(texto);
        for (var version = 1; version <= VersionMaxima; version++)
        {
            var capacidadBits = CodigosDatos(version) * 8;
            var bitsCuenta = version < 10 ? 8 : 16;
            if (4 + bitsCuenta + bytes.Length * 8 > capacidadBits) continue;
            var bits = new List<bool>();
            Agregar(bits, 0b0100, 4);
            Agregar(bits, bytes.Length, bitsCuenta);
            foreach (var b in bytes) Agregar(bits, b, 8);
            Agregar(bits, 0, Math.Min(4, capacidadBits - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(false);
            var datos = new byte[capacidadBits / 8];
            for (var i = 0; i < bits.Count; i++) if (bits[i]) datos[i / 8] |= (byte)(0x80 >> (i % 8));
            var relleno = 0;
            for (var i = bits.Count / 8; i < datos.Length; i++) datos[i] = (byte)(relleno++ % 2 == 0 ? 0xEC : 0x11);
            return new CodigoQr(version, datos);
        }
        throw new ArgumentException("El texto es demasiado largo para el QR.", nameof(texto));
    }

    // Camino SVG de los módulos oscuros (una unidad por módulo), con zona de silencio de 4 módulos alrededor.
    public string CaminoSvg(int zonaSilencio = 4)
    {
        var sb = new StringBuilder();
        for (var y = 0; y < Tamano; y++)
            for (var x = 0; x < Tamano; x++)
                if (_modulos[y, x]) sb.Append('M').Append(x + zonaSilencio).Append(',').Append(y + zonaSilencio).Append("h1v1h-1z");
        return sb.ToString();
    }

    // ----- Capacidad -----

    private static int ModulosDeDatosBrutos(int version)
    {
        var resultado = (16 * version + 128) * version + 64;
        if (version >= 2)
        {
            var alineaciones = version / 7 + 2;
            resultado -= (25 * alineaciones - 10) * alineaciones - 55;
            if (version >= 7) resultado -= 36;
        }
        return resultado;
    }

    private static int CodigosDatos(int version) =>
        ModulosDeDatosBrutos(version) / 8 - CorreccionPorBloque[version - 1] * Bloques[version - 1];

    private static void Agregar(List<bool> bits, int valor, int cantidad)
    {
        for (var i = cantidad - 1; i >= 0; i--) bits.Add(((valor >> i) & 1) != 0);
    }

    // ----- Reed-Solomon -----

    private byte[] AgregarCorreccion(byte[] datos)
    {
        var bloques = Bloques[Version - 1];
        var correccion = CorreccionPorBloque[Version - 1];
        var totalBrutos = ModulosDeDatosBrutos(Version) / 8;
        var bloquesCortos = bloques - totalBrutos % bloques;
        var largoCorto = totalBrutos / bloques;
        var divisor = DivisorReedSolomon(correccion);
        var partes = new List<(byte[] Datos, byte[] Correccion)>();
        for (int i = 0, k = 0; i < bloques; i++)
        {
            var largo = largoCorto - correccion + (i < bloquesCortos ? 0 : 1);
            var bloque = datos[k..(k + largo)];
            k += largo;
            partes.Add((bloque, RestoReedSolomon(bloque, divisor)));
        }
        var resultado = new List<byte>();
        for (var i = 0; i < partes[^1].Datos.Length; i++)
            foreach (var parte in partes)
                if (i < parte.Datos.Length) resultado.Add(parte.Datos[i]);
        for (var i = 0; i < correccion; i++)
            foreach (var parte in partes) resultado.Add(parte.Correccion[i]);
        return [.. resultado];
    }

    private static byte[] DivisorReedSolomon(int grado)
    {
        var resultado = new byte[grado];
        resultado[grado - 1] = 1;
        var raiz = 1;
        for (var i = 0; i < grado; i++)
        {
            for (var j = 0; j < grado; j++)
            {
                resultado[j] = Multiplicar(resultado[j], raiz);
                if (j + 1 < grado) resultado[j] ^= resultado[j + 1];
            }
            raiz = Multiplicar(raiz, 0x02);
        }
        return resultado;
    }

    private static byte[] RestoReedSolomon(byte[] datos, byte[] divisor)
    {
        var resultado = new byte[divisor.Length];
        foreach (var b in datos)
        {
            var factor = b ^ resultado[0];
            Array.Copy(resultado, 1, resultado, 0, resultado.Length - 1);
            resultado[^1] = 0;
            for (var i = 0; i < resultado.Length; i++) resultado[i] ^= Multiplicar(divisor[i], factor);
        }
        return resultado;
    }

    private static byte Multiplicar(int x, int y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    // ----- Patrones de función -----

    private void DibujarFuncion()
    {
        for (var i = 0; i < Tamano; i++)
        {
            Poner(6, i, i % 2 == 0);
            Poner(i, 6, i % 2 == 0);
        }
        Buscador(3, 3);
        Buscador(Tamano - 4, 3);
        Buscador(3, Tamano - 4);
        var posiciones = PosicionesAlineacion();
        for (var i = 0; i < posiciones.Length; i++)
            for (var j = 0; j < posiciones.Length; j++)
            {
                var esquina = (i == 0 && j == 0) || (i == 0 && j == posiciones.Length - 1) || (i == posiciones.Length - 1 && j == 0);
                if (!esquina) Alineacion(posiciones[i], posiciones[j]);
            }
        DibujarFormato(0);
        DibujarVersion();
    }

    private int[] PosicionesAlineacion()
    {
        if (Version == 1) return [];
        var cantidad = Version / 7 + 2;
        var paso = (Version * 8 + cantidad * 3 + 5) / (cantidad * 4 - 4) * 2;
        var resultado = new int[cantidad];
        resultado[0] = 6;
        for (int i = cantidad - 1, pos = Tamano - 7; i >= 1; i--, pos -= paso) resultado[i] = pos;
        return resultado;
    }

    private void Buscador(int cx, int cy)
    {
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                var distancia = Math.Max(Math.Abs(dx), Math.Abs(dy));
                var x = cx + dx; var y = cy + dy;
                if (x >= 0 && x < Tamano && y >= 0 && y < Tamano) Poner(x, y, distancia != 2 && distancia != 4);
            }
    }

    private void Alineacion(int cx, int cy)
    {
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                Poner(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
    }

    private void Poner(int x, int y, bool oscuro)
    {
        _modulos[y, x] = oscuro;
        _funcion[y, x] = true;
    }

    // Formato: nivel L = 01; los 15 bits llevan BCH(15,5) y una máscara fija.
    private void DibujarFormato(int mascara)
    {
        var datos = (0b01 << 3) | mascara;
        var resto = datos;
        for (var i = 0; i < 10; i++) resto = (resto << 1) ^ ((resto >> 9) * 0x537);
        var bits = ((datos << 10) | resto) ^ 0x5412;
        for (var i = 0; i <= 5; i++) Poner(8, i, Bit(bits, i));
        Poner(8, 7, Bit(bits, 6));
        Poner(8, 8, Bit(bits, 7));
        Poner(7, 8, Bit(bits, 8));
        for (var i = 9; i < 15; i++) Poner(14 - i, 8, Bit(bits, i));
        for (var i = 0; i < 8; i++) Poner(Tamano - 1 - i, 8, Bit(bits, i));
        for (var i = 8; i < 15; i++) Poner(8, Tamano - 15 + i, Bit(bits, i));
        Poner(8, Tamano - 8, true);
    }

    private void DibujarVersion()
    {
        if (Version < 7) return;
        var resto = Version;
        for (var i = 0; i < 12; i++) resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
        var bits = (Version << 12) | resto;
        for (var i = 0; i < 18; i++)
        {
            var oscuro = Bit(bits, i);
            var a = Tamano - 11 + i % 3;
            var b = i / 3;
            Poner(a, b, oscuro);
            Poner(b, a, oscuro);
        }
    }

    private static bool Bit(int valor, int indice) => ((valor >> indice) & 1) != 0;

    // ----- Datos, máscaras y penalización -----

    private void ColocarDatos(byte[] datos)
    {
        var i = 0;
        for (var derecha = Tamano - 1; derecha >= 1; derecha -= 2)
        {
            if (derecha == 6) derecha = 5;
            for (var vertical = 0; vertical < Tamano; vertical++)
                for (var j = 0; j < 2; j++)
                {
                    var x = derecha - j;
                    var arriba = ((derecha + 1) & 2) == 0;
                    var y = arriba ? Tamano - 1 - vertical : vertical;
                    if (_funcion[y, x] || i >= datos.Length * 8) continue;
                    _modulos[y, x] = Bit(datos[i >> 3], 7 - (i & 7));
                    i++;
                }
        }
    }

    private int ElegirMascara()
    {
        var mejor = 0;
        var menorPenalizacion = int.MaxValue;
        for (var mascara = 0; mascara < 8; mascara++)
        {
            Aplicar(mascara);
            DibujarFormato(mascara);
            var penalizacion = Penalizacion();
            if (penalizacion < menorPenalizacion) { mejor = mascara; menorPenalizacion = penalizacion; }
            Aplicar(mascara); // la máscara es su propia inversa
        }
        Aplicar(mejor);
        DibujarFormato(mejor);
        return mejor;
    }

    private void Aplicar(int mascara)
    {
        for (var y = 0; y < Tamano; y++)
            for (var x = 0; x < Tamano; x++)
            {
                var invertir = mascara switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0
                };
                if (invertir && !_funcion[y, x]) _modulos[y, x] = !_modulos[y, x];
            }
    }

    private int Penalizacion()
    {
        var resultado = 0;
        for (var eje = 0; eje < 2; eje++)
        {
            for (var a = 0; a < Tamano; a++)
            {
                var corrida = 1;
                for (var b = 1; b < Tamano; b++)
                {
                    if (Leer(eje, a, b) == Leer(eje, a, b - 1)) { corrida++; if (corrida == 5) resultado += 3; else if (corrida > 5) resultado++; }
                    else corrida = 1;
                }
                // Patrón 1:1:3:1:1 con cuatro módulos claros a un lado.
                for (var b = 0; b + 10 < Tamano; b++)
                {
                    if (Coincide(eje, a, b, [true, false, true, true, true, false, true, false, false, false, false])
                        || Coincide(eje, a, b, [false, false, false, false, true, false, true, true, true, false, true])) resultado += 40;
                }
            }
        }
        for (var y = 0; y < Tamano - 1; y++)
            for (var x = 0; x < Tamano - 1; x++)
            {
                var c = _modulos[y, x];
                if (c == _modulos[y, x + 1] && c == _modulos[y + 1, x] && c == _modulos[y + 1, x + 1]) resultado += 3;
            }
        var oscuros = 0;
        foreach (var m in _modulos) if (m) oscuros++;
        var total = Tamano * Tamano;
        var k = (Math.Abs(oscuros * 20 - total * 10) + total - 1) / total - 1;
        return resultado + k * 10;
    }

    private bool Leer(int eje, int a, int b) => eje == 0 ? _modulos[a, b] : _modulos[b, a];

    private bool Coincide(int eje, int a, int b, bool[] patron)
    {
        for (var i = 0; i < patron.Length; i++) if (Leer(eje, a, b + i) != patron[i]) return false;
        return true;
    }
}
