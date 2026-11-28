namespace Muebleria.IntegrationTests.Apoyo;

/// <summary>
/// Reloj de la API durante las pruebas: es la hora real más un desfase que la prueba puede adelantar.
/// Sirve para comprobar el cierre de sesión por inactividad sin esperar 30 minutos.
/// </summary>
public sealed class RelojPruebas : TimeProvider
{
    public TimeSpan Desfase { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Desfase;
}
