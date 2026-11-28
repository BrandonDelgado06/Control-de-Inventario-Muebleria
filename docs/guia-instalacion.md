# Guía de instalación en el taller

Cómo dejar el sistema funcionando en el equipo del taller, para que los demás equipos de la red local entren desde el navegador. Toma unos 30 minutos.

**Qué se instala:** SQL Server 2022 Express (la base de datos) y el sistema como **servicio de Windows**: arranca solo al encender el equipo, no necesita ninguna ventana abierta y se reinicia si falla. El sistema queda en `http://<ip-del-equipo>:5000`.

**Requisitos del equipo:** Windows 10 u 11 de 64 bits, 4 GB de RAM y 10 GB libres. No hace falta instalar .NET ni Node.js: el programa publicado ya los incluye.

## 1. Preparar el programa (en el equipo de desarrollo)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
```

Crea la carpeta `publicado` con el ejecutable, el sitio web y la subcarpeta `instalacion` (scripts y esta guía). Copia la carpeta `publicado` completa al equipo del taller, por ejemplo con una USB.

## 2. Instalar SQL Server 2022 Express (en el equipo del taller)

1. Descarga SQL Server 2022 Express desde el sitio oficial de Microsoft y elige la instalación **Personalizada**.
2. Instancia con nombre: `SQLEXPRESS` (la que trae por defecto).
3. En **Configuración del motor de base de datos**, elige **Modo mixto** (autenticación de SQL Server y de Windows) y define una contraseña para `sa`. Guárdala en un lugar seguro: no la usa el sistema.
4. Agrega tu usuario de Windows como administrador de SQL Server.
5. Instala también las **herramientas de línea de comandos** (`sqlcmd`). Si no vienen con el instalador, se descargan aparte desde Microsoft.

## 3. Crear la base de datos y su usuario

Abre `instalacion\01-usuario-app.sql` con el Bloc de notas y cambia `CAMBIAR_ESTA_CONTRASENA` por una contraseña segura (mínimo 8 caracteres, con mayúsculas, minúsculas y números). Esa contraseña la pedirá el instalador en el paso 4. Luego, en PowerShell:

```powershell
cd <ruta>\publicado\instalacion
sqlcmd -S .\SQLEXPRESS -E -C -i 01-usuario-app.sql
```

El usuario `muebleria_app` solo tiene los permisos que el sistema necesita: leer y escribir datos, aplicar migraciones y hacer y restaurar respaldos. No es administrador del servidor.

## 4. Instalar el servicio

Abre PowerShell **como administrador** y ejecuta:

```powershell
cd <ruta>\publicado\instalacion
powershell -ExecutionPolicy Bypass -File instalar-servicio.ps1
```

El script:

1. Copia el programa a `C:\InventarioMuebleria`.
2. Pide la contraseña de `muebleria_app` (paso 3) y la contraseña inicial del usuario `admin`, y las guarda en `C:\InventarioMuebleria\appsettings.Production.json`. Solo los administradores del equipo pueden leer ese archivo.
3. Registra el servicio **Inventario Mueblería** con inicio automático.
4. Abre el puerto 5000 en el firewall, solo para redes **privadas**.
5. Inicia el servicio. La primera vez crea las tablas, los roles, los permisos y el usuario `admin`.

Al final muestra las dos direcciones: `http://localhost:5000` para ese equipo y `http://<ip>:5000` para los demás.

Parámetros opcionales: `-Carpeta D:\Inventario`, `-ServidorSql .\OTRAINSTANCIA`, `-Puerto 8080`.

Después de instalar, conviene ejecutar `02-bitacora-solo-insercion.sql` para que ni el usuario de la base pueda modificar o borrar la bitácora (RF-03):

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -i 02-bitacora-solo-insercion.sql
```

## 5. Primer ingreso

1. Abre `http://localhost:5000` e ingresa con `admin` y la contraseña del paso 4.
2. Cambia esa contraseña en **Usuarios**.
3. Crea los usuarios del taller (encargado de bodega y trabajadores) con su rol.
4. Registra las ubicaciones, las categorías y los artículos.
5. Borra la línea `AdminContrasena` de `appsettings.Production.json`: ya no se necesita.

En los otros equipos basta con abrir Chrome, Edge o Firefox en `http://<ip>:5000`. Para que la dirección no cambie, asigna una IP fija al equipo del taller en el router.

La red de Windows debe estar marcada como **Privada** (Configuración > Red e Internet > propiedades de la red). En una red pública el firewall bloquea la entrada.

## 6. Respaldo semanal (RNF-07)

Una vez por semana, el administrador:

1. Entra a **Respaldos** y pulsa **Generar respaldo**. La pantalla muestra la carpeta donde quedó el archivo `.bak`.
2. Copia ese `.bak` a una USB o disco externo.
3. Copia también la carpeta `C:\InventarioMuebleria\App_Data\fotos`. **Las fotografías de los artículos no van dentro del respaldo de la base de datos.**

Si pasan 7 días sin respaldo, el sistema lo avisa en **Alertas**. Si el sistema no abre, el respaldo se puede hacer igual con `instalacion\respaldo-manual.sql`:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -i respaldo-manual.sql -v CARPETA="C:\Respaldos"
```

Restaurar se hace desde **Respaldos > Restaurar**. Antes de restaurar, el sistema guarda una copia automática del estado actual.

## 7. Actualizar a una versión nueva

Genera de nuevo la carpeta `publicado` (paso 1), cópiala al taller y vuelve a ejecutar `instalar-servicio.ps1` como administrador. El script detiene el servicio, reemplaza el programa y lo vuelve a iniciar. **Conserva** `appsettings.Production.json` y `App_Data`, donde están las fotos y las claves de las sesiones. Si la versión nueva trae cambios en la base, se aplican solos al arrancar. Antes de actualizar, haz un respaldo.

## Problemas frecuentes

| Síntoma | Qué revisar |
|---|---|
| El script dice que el servicio no respondió | Visor de eventos > Registros de Windows > Aplicación, origen `InventarioMuebleria`. Casi siempre es la contraseña de `muebleria_app` o el nombre de la instancia. Corrige `appsettings.Production.json` y reinicia con `Restart-Service InventarioMuebleria`. |
| Funciona en el equipo del taller pero no en los otros | Que la red sea Privada, que los dos equipos estén en la misma red y que la IP sea la correcta. |
| "Login failed for user 'muebleria_app'" | SQL Server no está en Modo mixto (paso 2.3). Se cambia en SQL Server Management Studio > propiedades del servidor > Seguridad, y luego hay que reiniciar SQL Server. |
| Se olvidó la contraseña de `admin` | Otro administrador la restablece en **Usuarios**. Por eso conviene que el taller tenga dos usuarios con rol de administrador. |

Para quitar el servicio: `instalacion\desinstalar-servicio.ps1` como administrador. No borra la carpeta ni la base de datos.
