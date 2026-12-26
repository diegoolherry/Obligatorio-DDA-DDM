using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

// Console checks: no server, credentials, database or additional test packages.
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var failures = 0;
var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (condition) Console.WriteLine($"PASS: {name}");
    else { failures++; Console.Error.WriteLine($"FAIL: {name}"); }
}

var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
var apiProgram = File.ReadAllText(Path.Combine(root, "src/Api/API-Berruti/API-Berruti/Program.cs"));
Check(apiProgram.Contains("new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)"),
    "API still registers the tested enum converter");
Check(!Directory.Exists(Path.Combine(root, "src/Shared")), "Shared directory removed");

var surfaces = new[]
{
    (Assembly: "API-Berruti", Namespace: "API_Berruti.DTOs.Authentication", Project: "src/Api/API-Berruti/API-Berruti/API-Berruti.csproj"),
    (Assembly: "Web-App", Namespace: "Web_App.Models.Authentication", Project: "src/Web/Web-App/Web-App/Web-App.csproj")
};
foreach (var surface in surfaces)
{
    var assembly = Assembly.Load(surface.Assembly);
    Check(!File.ReadAllText(Path.Combine(root, surface.Project)).Contains("ProjectReference"),
        $"{surface.Assembly}: no project dependency on Shared or the other application");
    Check(!assembly.GetReferencedAssemblies().Any(a => a.Name == "Berruti.Contracts"),
        $"{surface.Assembly}: no compiled Shared dependency");
    var request = assembly.GetType(surface.Namespace + ".SolicitudIngresoDto");
    var success = assembly.GetType(surface.Namespace + ".RespuestaIngresoDto");
    var rejection = assembly.GetType(surface.Namespace + ".RespuestaErrorIngresoDto");
    var roles = assembly.GetType(surface.Namespace + ".RolIngreso");
    Check(request != null && success != null && rejection != null && roles != null,
        $"{surface.Assembly}: owns all four authentication types");
    if (request == null || success == null || rejection == null || roles == null) continue;

    Check(new[] { request, success, rejection, roles }.All(t => t.Assembly == assembly),
        $"{surface.Assembly}: types belong to its own assembly");
    // FIN-045-01: la API suma Vendedor; la Web lo incorpora con sus pantallas.
    string[] esperados = surface.Assembly == "API-Berruti"
        ? ["Pasajero", "Cobrador", "Administrador", "Vendedor"] : ["Pasajero", "Cobrador", "Administrador"];
    Check(Enum.GetNames(roles).SequenceEqual(esperados),
        $"{surface.Assembly}: role names preserved");

    var examples = new[]
    {
        (Type: request, Json: "{\"correo\":\"prueba@example.invalid\",\"contrasena\":\"x\"}"),
        (Type: success, Json: "{\"identificadorUsuario\":\"opaco-de-prueba\",\"rol\":\"administrador\",\"token\":\"token-opaco-de-prueba\",\"venceEnUtc\":\"2026-01-08T00:00:00Z\"}"),
        (Type: rejection, Json: "{\"codigo\":\"ingresoRechazado\",\"mensaje\":\"No se pudo ingresar con las credenciales proporcionadas.\"}")
    };
    foreach (var example in examples)
    {
        var instance = JsonSerializer.Deserialize(example.Json, example.Type, options)!;
        var actual = JsonSerializer.Serialize(instance, example.Type, options);
        // JsonElement compares decoded values rather than escaping accents differently.
        var expectedFields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(example.Json)!;
        var actualFields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(actual)!;
        Check(expectedFields.Count == actualFields.Count && expectedFields.All(pair =>
            actualFields.TryGetValue(pair.Key, out var value) && JsonElement.DeepEquals(pair.Value, value)),
            $"{surface.Assembly}: exact JSON fields, types and roundtrip for {example.Type.Name}");
    }
    Check(JsonSerializer.Serialize(Activator.CreateInstance(success), success, options) ==
        "{\"identificadorUsuario\":\"\",\"rol\":\"pasajero\",\"token\":\"\",\"venceEnUtc\":\"\"}", $"{surface.Assembly}: default success preserves old fields and adds empty session fields");
    foreach (var invalid in new[] { "0", "999", "\"0\"", "\"desconocido\"", "[\"pasajero\"]", "[]", "null" })
    {
        var rejected = false;
        try { JsonSerializer.Deserialize("{\"rol\":" + invalid + "}", success, options); }
        catch (JsonException) { rejected = true; }
        Check(rejected, $"{surface.Assembly}: rejects rol {invalid}");
    }
    var invalidEnumRejected = false;
    try { JsonSerializer.Serialize(Enum.ToObject(roles, 999), roles, options); }
    catch (JsonException) { invalidEnumRejected = true; }
    Check(invalidEnumRejected, $"{surface.Assembly}: rejects undefined output role");
    Check(success.GetProperty("Rol")?.PropertyType == roles && success.GetProperty("Roles") == null,
        $"{surface.Assembly}: session exposes a single Rol and no Roles collection");
    Check(JsonSerializer.Serialize(JsonSerializer.Deserialize("{\"rol\":\"cobrador\"}", success, options), success, options) ==
        "{\"identificadorUsuario\":\"\",\"rol\":\"cobrador\",\"token\":\"\",\"venceEnUtc\":\"\"}", $"{surface.Assembly}: single rol roundtrip");

    var cases = new (string? Email, string? Password, string? Error)[]
    {
        (null, "x", "El correo es obligatorio."),
        ("", "x", "El correo es obligatorio."),
        ("   ", "x", "El correo es obligatorio."),
        ("no-es-correo", "x", "El correo no es válido."),
        ("prueba@example.invalid", null, "La contraseña es obligatoria."),
        ("prueba@example.invalid", "", "La contraseña es obligatoria."),
        ("prueba@example.invalid", "   ", "La contraseña es obligatoria."),
        ("prueba@example.invalid", "x", null)
    };
    foreach (var item in cases)
    {
        var instance = Activator.CreateInstance(request)!;
        request.GetProperty("Correo")!.SetValue(instance, item.Email);
        request.GetProperty("Contrasena")!.SetValue(instance, item.Password);
        var errors = new List<ValidationResult>();
        var valid = Validator.TryValidateObject(instance, new ValidationContext(instance), errors, true);
        Check(item.Error == null ? valid && errors.Count == 0 :
            !valid && errors.Count == 1 && errors[0].ErrorMessage == item.Error,
            $"{surface.Assembly}: validation case {Array.IndexOf(cases, item) + 1}");
    }
    // FIN-023: sign-up contract owned by each application.
    var regRequest = assembly.GetType(surface.Namespace + ".SolicitudRegistroDto");
    var regResponse = assembly.GetType(surface.Namespace + ".RespuestaRegistroDto");
    Check(regRequest != null && regRequest.Assembly == assembly, $"{surface.Assembly}: owns SolicitudRegistroDto");
    if (regRequest != null)
    {
        var regJson = "{\"nombre\":\"Ana Prueba\",\"correo\":\"nueva@example.invalid\",\"contrasena\":\"ficticia-1\"}";
        var regInstance = JsonSerializer.Deserialize(regJson, regRequest, options)!;
        Check(JsonSerializer.Serialize(regInstance, regRequest, options) == regJson, $"{surface.Assembly}: exact JSON roundtrip for SolicitudRegistroDto");
        Check(regRequest.GetProperties().Select(p => p.Name).OrderBy(n => n).SequenceEqual(new[] { "Contrasena", "Correo", "Nombre" }),
            $"{surface.Assembly}: sign-up request has no role field");
        var regCases = new (string? Name, string? Email, string? Password, string[] Errors)[]
        {
            ("Ana", "nueva@example.invalid", "12345678", Array.Empty<string>()),
            (null, "nueva@example.invalid", "12345678", new[] { "El nombre es obligatorio." }),
            ("   ", "nueva@example.invalid", "12345678", new[] { "El nombre es obligatorio." }),
            (new string('n', 101), "nueva@example.invalid", "12345678", new[] { "El nombre admite hasta 100 caracteres." }),
            (new string('n', 100), "nueva@example.invalid", "12345678", Array.Empty<string>()),
            ("Ana", null, "12345678", new[] { "El correo es obligatorio." }),
            ("Ana", "no-es-correo", "12345678", new[] { "El correo no es válido." }),
            ("Ana", new string('a', 250) + "@x.co", "12345678", new[] { "El correo admite hasta 254 caracteres." }),
            ("Ana", "nueva@example.invalid", null, new[] { "La contraseña es obligatoria." }),
            ("Ana", "nueva@example.invalid", "1234567", new[] { "La contraseña debe tener entre 8 y 255 caracteres." }),
            ("Ana", "nueva@example.invalid", new string('p', 255), Array.Empty<string>()),
            ("Ana", "nueva@example.invalid", new string('p', 256), new[] { "La contraseña debe tener entre 8 y 255 caracteres." })
        };
        for (int i = 0; i < regCases.Length; i++)
        {
            var c = regCases[i];
            var inst = Activator.CreateInstance(regRequest)!;
            regRequest.GetProperty("Nombre")!.SetValue(inst, c.Name);
            regRequest.GetProperty("Correo")!.SetValue(inst, c.Email);
            regRequest.GetProperty("Contrasena")!.SetValue(inst, c.Password);
            var errs = new List<ValidationResult>();
            var ok = Validator.TryValidateObject(inst, new ValidationContext(inst), errs, true);
            Check(ok == (c.Errors.Length == 0) && errs.Select(e => e.ErrorMessage!).OrderBy(e => e).SequenceEqual(c.Errors.OrderBy(e => e)),
                $"{surface.Assembly}: sign-up validation case {i + 1}");
        }
    }
    if (surface.Assembly == "Web-App")
    {
        Check(regResponse != null && regResponse.Assembly == assembly, "Web-App: owns RespuestaRegistroDto");
        if (regResponse != null)
        {
            var responseJson = "{\"correo\":\"nueva@example.invalid\",\"rol\":\"pasajero\"}";
            var parsed = JsonSerializer.Deserialize(responseJson, regResponse, options)!;
            Check(JsonSerializer.Serialize(parsed, regResponse, options) == responseJson, "Web-App: exact JSON roundtrip for RespuestaRegistroDto");
        }
    }
    var blank = Activator.CreateInstance(request)!;
    var blankErrors = new List<ValidationResult>();
    Check(!Validator.TryValidateObject(blank, new ValidationContext(blank), blankErrors, true) &&
        blankErrors.Select(e => e.ErrorMessage).OrderBy(e => e).SequenceEqual(new[]
        { "El correo es obligatorio.", "La contraseña es obligatoria." }),
        $"{surface.Assembly}: defaults preserve both required messages");
}
// FIN-044: request contracts of password recovery (API only; the Web adds its own in T4).
foreach (var (typeName, json, expected) in new (string, string, string[])[]
{
    ("SolicitudRecuperacionDto", "{\"correo\":\"prueba@example.invalid\"}", []),
    ("SolicitudRecuperacionDto", "{}", ["El correo es obligatorio."]),
    ("SolicitudRecuperacionDto", "{\"correo\":\"no-es-correo\"}", ["El correo no es válido."]),
    ("SolicitudRestablecimientoDto", "{\"token\":\"t\",\"contrasenaNueva\":\"12345678\"}", []),
    ("SolicitudRestablecimientoDto", "{}", ["El token es obligatorio.", "La contraseña es obligatoria."]),
    ("SolicitudRestablecimientoDto", "{\"token\":\"t\",\"contrasenaNueva\":\"1234567\"}", ["La contraseña debe tener entre 8 y 255 caracteres."]),
    ("SolicitudRestablecimientoDto", "{\"token\":\"t\",\"contrasenaNueva\":\"" + new string('c', 255) + "\"}", []),
    ("SolicitudRestablecimientoDto", "{\"token\":\"t\",\"contrasenaNueva\":\"" + new string('c', 256) + "\"}", ["La contraseña debe tener entre 8 y 255 caracteres."])
})
{
    var type = Assembly.Load("API-Berruti").GetType("API_Berruti.DTOs.Authentication." + typeName)!;
    var instance = JsonSerializer.Deserialize(json, type, options)!;
    var errors = new List<ValidationResult>();
    Validator.TryValidateObject(instance, new ValidationContext(instance), errors, true);
    Check(errors.Select(e => e.ErrorMessage!).Order().SequenceEqual(expected.Order()),
        $"API-Berruti: {typeName} validation ({string.Join(" ", expected)})");
}
Console.WriteLine($"{checks - failures}/{checks} checks passed");
return failures == 0 ? 0 : 1;
