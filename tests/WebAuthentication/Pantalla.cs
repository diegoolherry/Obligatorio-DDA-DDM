// Renderizador mínimo para probar páginas interactivas sin navegador ni paquetes nuevos:
// monta el componente real, lee su árbol y dispara los mismos eventos que un clic o un cambio.
#pragma warning disable BL0006 // RenderTreeFrame es de bajo nivel; acá solo se usa en pruebas.
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging.Abstractions;

sealed class Nodo
{
    public string Etiqueta = "";
    public string Texto = "";
    public string Marcado = ""; // HTML fijo que Blazor entrega como un solo bloque
    public int Componente;
    public readonly Dictionary<string, object?> Atributos = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, ulong> Eventos = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<Nodo> Hijos = [];
    public string? Valor(string atributo) => Atributos.TryGetValue(atributo, out var v) ? v?.ToString() : null;
    public bool Deshabilitado => Atributos.TryGetValue("disabled", out var v) && v is not false;
    public IEnumerable<Nodo> Todos() => Hijos.SelectMany(h => h.Todos()).Prepend(this);
    public string TextoCompleto() => Regex.Replace(string.Concat(Todos().Select(n => n.Texto + " ")), @"\s+", " ").Trim();
}

sealed class Pantalla(IServiceProvider servicios) : Renderer(servicios, NullLoggerFactory.Instance)
{
    private readonly Microsoft.AspNetCore.Components.Dispatcher _despachador = Microsoft.AspNetCore.Components.Dispatcher.CreateDefault();
    private int _raiz = -1; // sin montar: árbol vacío
    public Exception? Falla { get; private set; }
    public override Microsoft.AspNetCore.Components.Dispatcher Dispatcher => _despachador;
    protected override void HandleException(Exception exception) => Falla ??= exception;
    // Mientras se retiene, el «navegador» no confirmó el último dibujo y un segundo clic todavía llega al servidor.
    public TaskCompletionSource? Confirmacion { get; set; }
    // Textos y elementos agregados, quitados o cambiados: lo que un lector de pantalla volvería a anunciar.
    public int CambiosDeContenido { get; set; }
    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
    {
        for (var i = 0; i < renderBatch.UpdatedComponents.Count; i++)
            foreach (var edicion in renderBatch.UpdatedComponents.Array[i].Edits)
                if (edicion.Type is RenderTreeEditType.PrependFrame or RenderTreeEditType.RemoveFrame or RenderTreeEditType.UpdateText or RenderTreeEditType.UpdateMarkup) CambiosDeContenido++;
        return Confirmacion?.Task ?? Task.CompletedTask;
    }

    public Task MontarAsync(Type tipo, Dictionary<string, object?>? parametros = null) => Dispatcher.InvokeAsync(async () =>
    {
        ElementReferenceContext = new WebElementReferenceContext((Microsoft.JSInterop.IJSRuntime)servicios.GetService(typeof(Microsoft.JSInterop.IJSRuntime))!);
        var componente = InstantiateComponent(tipo);
        _raiz = AssignRootComponentId(componente);
        await RenderRootComponentAsync(_raiz, parametros is null ? ParameterView.Empty : ParameterView.FromDictionary(parametros));
    });

    public Nodo Arbol()
    {
        var raiz = new Nodo();
        if (_raiz < 0) return raiz;
        Dispatcher.InvokeAsync(() =>
        {
            var marcos = GetCurrentRenderTreeFrames(_raiz);
            Leer(marcos.Array, 0, marcos.Count, raiz, _raiz);
        }).GetAwaiter().GetResult();
        return raiz;
    }

    private void Leer(RenderTreeFrame[] marcos, int desde, int hasta, Nodo padre, int componente)
    {
        for (var i = desde; i < hasta; i++)
        {
            var marco = marcos[i];
            switch (marco.FrameType)
            {
                case RenderTreeFrameType.Element:
                    var nodo = new Nodo { Etiqueta = marco.ElementName, Componente = componente };
                    padre.Hijos.Add(nodo);
                    Leer(marcos, i + 1, i + marco.ElementSubtreeLength, nodo, componente);
                    i += marco.ElementSubtreeLength - 1;
                    break;
                case RenderTreeFrameType.Attribute:
                    if (marco.AttributeEventHandlerId != 0) padre.Eventos[marco.AttributeName] = marco.AttributeEventHandlerId;
                    else padre.Atributos[marco.AttributeName] = marco.AttributeValue;
                    break;
                case RenderTreeFrameType.ElementReferenceCapture:
                    padre.Atributos["referencia"] = marco.ElementReferenceCaptureId;
                    break;
                case RenderTreeFrameType.Text:
                    padre.Hijos.Add(new Nodo { Texto = marco.TextContent });
                    break;
                case RenderTreeFrameType.Markup:
                    padre.Hijos.Add(new Nodo { Marcado = marco.MarkupContent, Texto = WebUtility.HtmlDecode(Regex.Replace(marco.MarkupContent, "<[^>]*>", " ")) });
                    break;
                case RenderTreeFrameType.Component:
                    var hijos = GetCurrentRenderTreeFrames(marco.ComponentId);
                    Leer(hijos.Array, 0, hijos.Count, padre, marco.ComponentId);
                    i += marco.ComponentSubtreeLength - 1;
                    break;
                case RenderTreeFrameType.Region:
                    Leer(marcos, i + 1, i + marco.RegionSubtreeLength, padre, componente);
                    i += marco.RegionSubtreeLength - 1;
                    break;
            }
        }
    }

    public string Texto => Arbol().TextoCompleto();
    public bool ContieneMarcado(string html) => Arbol().Todos().Any(n => n.Marcado.Contains(html));
    public Nodo? Buscar(string etiqueta, string atributo, string valor) =>
        Arbol().Todos().FirstOrDefault(n => n.Etiqueta == etiqueta && n.Valor(atributo) == valor);
    public Nodo? Boton(string texto) =>
        Arbol().Todos().FirstOrDefault(n => n.Etiqueta == "button" && n.TextoCompleto() == texto);

    private Task Disparar(Nodo? nodo, string evento, EventArgs argumentos, EventFieldInfo? campo = null) =>
        nodo is null || !nodo.Eventos.TryGetValue(evento, out var id)
            ? Task.CompletedTask // el control no existe: la comprobación siguiente lo informa
            : Dispatcher.InvokeAsync(() => DispatchEventAsync(id, campo, argumentos));
    public Task Clic(Nodo? nodo) => Disparar(nodo, "onclick", new MouseEventArgs());
    public Task Cambiar(Nodo? nodo, string valor) => Disparar(nodo, "onchange", new ChangeEventArgs { Value = valor },
        nodo is null ? null : new EventFieldInfo { ComponentId = nodo.Componente, FieldValue = valor });
    public Task Marcar(Nodo? casilla, bool marcada) => Disparar(casilla, "onchange", new ChangeEventArgs { Value = marcada },
        casilla is null ? null : new EventFieldInfo { ComponentId = casilla.Componente, FieldValue = marcada });
    public Task Enviar(Nodo? formulario) => Disparar(formulario, "onsubmit", EventArgs.Empty);
}
