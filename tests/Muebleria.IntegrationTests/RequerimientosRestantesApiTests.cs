using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Muebleria.IntegrationTests.Apoyo;

namespace Muebleria.IntegrationTests;

/// <summary>
/// RF que antes se comprobaban solo con su pantalla: ubicaciones (RF-05, RF-06), bitácora (RF-04),
/// registro de herramientas y de materia prima (RF-10, RF-14), búsqueda y edición (RF-09) e historial (RF-22).
/// </summary>
[Collection(ApiCollection.Nombre)]
public class RequerimientosRestantesApiTests(ApiFixture api)
{
    private static string Unico(string prefijo) => $"{prefijo}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

    private static async Task<JsonNode> CategoriaAsync(HttpClient c, string nombre) =>
        (await c.GetJsonAsync("/api/categorias")).AsArray().First(x => x!["nombre"]!.GetValue<string>() == nombre)!;

    private static async Task<int> UbicacionAsync(HttpClient c, string nombre) =>
        (await c.GetJsonAsync("/api/ubicaciones")).AsArray().First(x => x!["nombre"]!.GetValue<string>() == nombre)!["id"]!.GetValue<int>();

    private static object Articulo(string codigo, string nombre, int categoriaId, int ubicacionId, string unidad = "pieza",
        string estado = "Nueva", Dictionary<int, string>? valores = null, decimal? stockInicial = null, string[]? alias = null) => new
    {
        codigo, nombre, categoriaId, ubicacionId, unidadMedida = unidad, stockMinimo = 1, estado,
        lote = (string?)null, fechaVencimiento = (string?)null, presentacion = (string?)null,
        alias = alias ?? [], valores = valores ?? new Dictionary<int, string>(), stockInicial,
    };

    [Fact(DisplayName = "RF-05 y RF-06: crear una ubicación y consultar los artículos que guarda")]
    public async Task Ubicacion_y_sus_articulos()
    {
        var admin = await api.ComoAsync("admin");
        var nombre = Unico("Bodega de pruebas");
        var ubicacion = await (await admin.PostJsonAsync("/api/ubicaciones", new { nombre, descripcion = "Segunda planta" })).LeerAsync();
        var uid = ubicacion["id"]!.GetValue<int>();

        // Categoría que ninguna otra prueba cuenta (el conteo físico de CP-44 cuenta los Herrajes).
        var manuales = (await CategoriaAsync(admin, "Herramientas manuales"))["id"]!.GetValue<int>();
        var codigo = Unico("HER-ESC");
        (await admin.PostJsonAsync("/api/articulos", Articulo(codigo, "Escuadra de carpintero", manuales, uid))).EnsureSuccessStatusCode();

        var enUbicacion = (await admin.GetJsonAsync($"/api/ubicaciones/{uid}/articulos")).AsArray();
        enUbicacion.Select(a => a!["codigo"]!.GetValue<string>()).Should().Equal(codigo);
        var filtrados = (await admin.GetJsonAsync($"/api/articulos?ubicacionId={uid}"))["items"]!.AsArray();
        filtrados.Should().ContainSingle().Which!["ubicacion"]!.GetValue<string>().Should().Be(nombre);
        (await admin.GetJsonAsync("/api/ubicaciones")).AsArray()
            .Single(u => u!["id"]!.GetValue<int>() == uid)!["cantidadArticulos"]!.GetValue<int>().Should().Be(1);

        // Un nombre repetido se rechaza y el trabajador no puede crear ubicaciones.
        (await admin.PostJsonAsync("/api/ubicaciones", new { nombre })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var trabajador = await api.ComoAsync("trabajador");
        (await trabajador.PostJsonAsync("/api/ubicaciones", new { nombre = Unico("Otra") })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact(DisplayName = "RF-04: la bitácora se filtra por módulo y por texto de la acción")]
    public async Task Bitacora_con_filtros()
    {
        var admin = await api.ComoAsync("admin");
        var nombre = Unico("Estante auditado");
        (await admin.PostJsonAsync("/api/ubicaciones", new { nombre })).EnsureSuccessStatusCode();

        var porModulo = (await admin.GetJsonAsync($"/api/bitacora?modulo=Ubicaciones&accion={Uri.EscapeDataString(nombre)}"))["items"]!.AsArray();
        var registro = porModulo.Should().ContainSingle().Which!;
        registro["accion"]!.GetValue<string>().Should().StartWith($"Crear ubicación {nombre}");
        registro["usuario"]!.GetValue<string>().Should().NotBeNullOrWhiteSpace();
        // El mismo texto filtrado por otro módulo no trae nada.
        (await admin.GetJsonAsync($"/api/bitacora?modulo=Movimientos&accion={Uri.EscapeDataString(nombre)}"))["items"]!.AsArray().Should().BeEmpty();
        (await admin.GetJsonAsync("/api/bitacora/modulos")).AsArray().Select(m => m!.GetValue<string>()).Should().Contain("Ubicaciones");
    }

    [Fact(DisplayName = "RF-10: registrar una herramienta con su estado; una lija sin número de grano se rechaza")]
    public async Task Registro_de_herramienta()
    {
        var admin = await api.ComoAsync("admin");
        var estante = await UbicacionAsync(admin, "Estante de herramientas");
        var manuales = (await CategoriaAsync(admin, "Herramientas manuales"))["id"]!.GetValue<int>();
        var codigo = Unico("HER-FOR");

        var creada = await (await admin.PostJsonAsync("/api/articulos",
            Articulo(codigo, "Formón de 1/2 pulgada", manuales, estante, estado: "Nueva", stockInicial: 3))).LeerAsync();
        creada["articulo"]!["tipoInventario"]!.GetValue<string>().Should().Be("Herramienta");
        creada["articulo"]!["estado"]!.GetValue<string>().Should().Be("Nueva");
        creada["articulo"]!["stockActual"]!.GetValue<decimal>().Should().Be(3);

        var lijas = (await CategoriaAsync(admin, "Lijas"))["id"]!.GetValue<int>();
        var sinGrano = await admin.PostJsonAsync("/api/articulos", Articulo(Unico("LIJ"), "Lija sin grano", lijas, estante));
        sinGrano.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "RF-14 y RF-22: materia prima nueva con existencia inicial y su historial de movimientos")]
    public async Task Materia_prima_e_historial()
    {
        var admin = await api.ComoAsync("admin");
        var encargado = await api.ComoAsync("encargado");
        var patio = await UbicacionAsync(admin, "Patio de madera");
        var madera = await CategoriaAsync(admin, "Madera");
        var especie = madera["campos"]!.AsArray().First(c => c!["nombre"]!.GetValue<string>() == "Especie")!["id"]!.GetValue<int>();
        var codigo = Unico("MAD-CED");

        var creada = await (await admin.PostJsonAsync("/api/articulos", Articulo(codigo, "Tabla de cedro 1x12", madera["id"]!.GetValue<int>(), patio,
            valores: new() { [especie] = "Cedro" }, stockInicial: 12))).LeerAsync();
        var id = creada["articulo"]!["id"]!.GetValue<int>();
        creada["articulo"]!["tipoInventario"]!.GetValue<string>().Should().Be("MateriaPrima");
        creada["campos"]!.AsArray().First(c => c!["campoId"]!.GetValue<int>() == especie)!["valor"]!.GetValue<string>().Should().Be("Cedro");

        (await encargado.PostJsonAsync("/api/movimientos", new { articuloId = id, tipo = "Salida", cantidad = 5, motivo = "Puertas de ropero" })).EnsureSuccessStatusCode();
        (await encargado.PostJsonAsync("/api/movimientos", new { articuloId = id, tipo = "Entrada", cantidad = 8, motivo = "Compra al aserradero" })).EnsureSuccessStatusCode();

        // Historial del artículo: del más reciente al más antiguo, y cada existencia encadena con la anterior.
        var historial = (await admin.GetJsonAsync($"/api/movimientos?articuloId={id}"))["items"]!.AsArray()
            .Select(m => (Tipo: m!["tipo"]!.GetValue<string>(), Antes: m["stockAnterior"]!.GetValue<decimal>(), Despues: m["stockNuevo"]!.GetValue<decimal>(), Usuario: m["usuario"]!.GetValue<string>()))
            .ToList();
        historial.Select(m => (m.Tipo, m.Antes, m.Despues)).Should().Equal(("Entrada", 7m, 15m), ("Salida", 12m, 7m), ("Entrada", 0m, 12m));
        historial.Should().OnlyContain(m => !string.IsNullOrWhiteSpace(m.Usuario));
        (await admin.ExistenciaAsync(id)).Should().Be(15);
    }

    [Fact(DisplayName = "RF-09: buscar por otro nombre y editar un artículo sin tocar su existencia")]
    public async Task Busqueda_por_alias_y_edicion()
    {
        var admin = await api.ComoAsync("admin");
        var encontrados = (await admin.GetJsonAsync($"/api/articulos?texto={Uri.EscapeDataString("taladro de batería")}"))["items"]!.AsArray();
        encontrados.Select(a => a!["codigo"]!.GetValue<string>()).Should().Contain("INS-TAL-01");

        var estante = await UbicacionAsync(admin, "Estante de herramientas");
        var manuales = (await CategoriaAsync(admin, "Herramientas manuales"))["id"]!.GetValue<int>();
        var codigo = Unico("HER-SER");
        var id = (await (await admin.PostJsonAsync("/api/articulos",
            Articulo(codigo, "Serrucho", manuales, estante, stockInicial: 4, alias: ["serrucho de costilla"]))).LeerAsync())["articulo"]!["id"]!.GetValue<int>();

        var editado = await (await admin.PutAsJsonAsync($"/api/articulos/{id}",
            Articulo(codigo, "Serrucho de 22 pulgadas", manuales, estante, estado: "Buena", alias: ["serrucho de costilla", "serrucho grande"]))).LeerAsync();
        editado["articulo"]!["nombre"]!.GetValue<string>().Should().Be("Serrucho de 22 pulgadas");
        editado["articulo"]!["estado"]!.GetValue<string>().Should().Be("Buena");
        editado["articulo"]!["stockActual"]!.GetValue<decimal>().Should().Be(4, "la existencia solo cambia con movimientos");
        (await admin.GetJsonAsync("/api/articulos?texto=serrucho%20grande"))["items"]!.AsArray()
            .Select(a => a!["codigo"]!.GetValue<string>()).Should().Contain(codigo);

        // El trabajador puede consultar, pero no editar.
        var trabajador = await api.ComoAsync("trabajador");
        (await trabajador.GetAsync($"/api/articulos/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await trabajador.PutAsJsonAsync($"/api/articulos/{id}", Articulo(codigo, "X", manuales, estante))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
