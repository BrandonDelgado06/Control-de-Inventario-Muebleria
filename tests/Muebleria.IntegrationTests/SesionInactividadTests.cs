using System.Net;
using FluentAssertions;
using Muebleria.IntegrationTests.Apoyo;

namespace Muebleria.IntegrationTests;

/// <summary>RF-01: la sesión se cierra sola después de 30 minutos sin actividad.</summary>
[Collection(ApiCollection.Nombre)]
public class SesionInactividadTests(ApiFixture api)
{
    [Fact(DisplayName = "RF-01: la sesión sigue activa mientras se usa y se cierra tras 30 minutos sin actividad")]
    public async Task Cierre_por_inactividad()
    {
        try
        {
            var c = await api.ComoAsync("trabajador");

            // Cada uso antes de los 30 minutos renueva la sesión (expiración deslizante).
            api.Reloj.Desfase = TimeSpan.FromMinutes(20);
            (await c.GetAsync("/api/auth/sesion")).StatusCode.Should().Be(HttpStatusCode.OK);
            api.Reloj.Desfase = TimeSpan.FromMinutes(45);   // 45 desde el ingreso, 25 desde el último uso
            (await c.GetAsync("/api/auth/sesion")).StatusCode.Should().Be(HttpStatusCode.OK);

            // 31 minutos sin actividad: la API ya no acepta la cookie.
            api.Reloj.Desfase = TimeSpan.FromMinutes(45 + 31);
            (await c.GetAsync("/api/auth/sesion")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await c.GetAsync("/api/articulos")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            api.Reloj.Desfase = TimeSpan.Zero;
        }
    }
}
