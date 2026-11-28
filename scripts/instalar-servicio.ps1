# Instala o actualiza el sistema como servicio de Windows en el equipo del taller.
# Ejecutar en PowerShell como administrador, desde la carpeta "publicado\instalacion":
#   powershell -ExecutionPolicy Bypass -File instalar-servicio.ps1
#
# - Copia el programa a C:\InventarioMuebleria (o a -Carpeta).
# - La primera vez pide la contraseña del usuario muebleria_app de SQL Server y la del administrador
#   del sistema, y las guarda en appsettings.Production.json (solo en ese equipo).
# - Registra el servicio "InventarioMuebleria" con inicio automático y reinicio si falla.
# - Abre el puerto en el firewall solo para redes privadas, para que los otros equipos del taller entren.
# Al actualizar conserva appsettings.Production.json y App_Data (fotos y claves de sesión).

param(
  [string]$Carpeta = 'C:\InventarioMuebleria',
  [string]$ServidorSql = '.\SQLEXPRESS',
  [int]$Puerto = 5000
)

$ErrorActionPreference = 'Stop'
$servicio = 'InventarioMuebleria'
$origen = Split-Path -Parent $PSScriptRoot   # carpeta "publicado"

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { Write-Error 'Abre PowerShell como administrador y vuelve a ejecutar el script.' }
if (-not (Test-Path "$origen\Muebleria.Api.exe")) { Write-Error "No se encontró Muebleria.Api.exe en $origen. Ejecuta el script desde publicado\instalacion." }

function Texto([Security.SecureString]$s) {
  [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s))
}

# 1. Detener el servicio si ya existe (actualización)
$existe = Get-Service $servicio -ErrorAction SilentlyContinue
if ($existe -and $existe.Status -ne 'Stopped') { Write-Host 'Deteniendo el servicio...'; Stop-Service $servicio; Start-Sleep 2 }

# 2. Copiar el programa sin tocar la configuración ni los datos del equipo
Write-Host "Copiando el programa a $Carpeta..."
New-Item -ItemType Directory -Force $Carpeta | Out-Null
robocopy $origen $Carpeta /E /NFL /NDL /NJH /NJS /XD instalacion App_Data /XF appsettings.Production.json | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Error "robocopy falló (código $LASTEXITCODE)." }

# 3. Configuración de producción (solo la primera vez)
$config = Join-Path $Carpeta 'appsettings.Production.json'
if (-not (Test-Path $config)) {
  Write-Host ''
  Write-Host 'Primera instalación: se necesitan dos contraseñas.' -ForegroundColor Cyan
  $claveBd = Texto (Read-Host 'Contraseña del usuario muebleria_app de SQL Server (la de 01-usuario-app.sql)' -AsSecureString)
  $claveAdmin = Texto (Read-Host 'Contraseña inicial para el usuario admin del sistema' -AsSecureString)
  $json = [ordered]@{
    Urls              = "http://0.0.0.0:$Puerto"
    ConnectionStrings = @{ Inventario = "Server=$ServidorSql;Database=MuebleriaInventario;User Id=muebleria_app;Password=$claveBd;TrustServerCertificate=True" }
    Seed              = @{ DatosEjemplo = $false; AdminContrasena = $claveAdmin }
  } | ConvertTo-Json -Depth 3
  [IO.File]::WriteAllText($config, $json, [Text.UTF8Encoding]::new($false))
  # Solo los administradores del equipo y el servicio pueden leer el archivo con las contraseñas.
  icacls $config /inheritance:r /grant:r '*S-1-5-32-544:F' '*S-1-5-18:F' | Out-Null   # Administradores y SYSTEM (por SID, sirve en cualquier idioma)
}

# 4. Registrar el servicio
if (-not $existe) {
  Write-Host 'Registrando el servicio de Windows...'
  New-Service -Name $servicio -DisplayName 'Inventario Mueblería' -Description 'Control de Inventario Mueblería (API y sitio web).' `
    -BinaryPathName "`"$Carpeta\Muebleria.Api.exe`"" -StartupType Automatic | Out-Null
  sc.exe failure $servicio reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
}

# 5. Permitir la entrada desde la red privada del taller
if (-not (Get-NetFirewallRule -DisplayName 'Inventario Mueblería' -ErrorAction SilentlyContinue)) {
  New-NetFirewallRule -DisplayName 'Inventario Mueblería' -Direction Inbound -Protocol TCP -LocalPort $Puerto -Action Allow -Profile Private | Out-Null
}

# 6. Arrancar y comprobar
Write-Host 'Iniciando el servicio (la primera vez crea la base de datos)...'
Start-Service $servicio
$ok = $false
for ($i = 0; $i -lt 45 -and -not $ok; $i++) {
  Start-Sleep 2
  try { Invoke-WebRequest "http://localhost:$Puerto/api/auth/sesion" -UseBasicParsing -TimeoutSec 3 | Out-Null; $ok = $true }
  catch { if ($_.Exception.Response) { $ok = $true } }   # 401 = ya responde
}
if (-not $ok) { Write-Error "El servicio no respondió. Revisa el Visor de eventos > Registros de Windows > Aplicación (origen $servicio)." }

$ip = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | Select-Object -First 1).IPAddress
Write-Host ''
Write-Host 'Sistema instalado y funcionando.' -ForegroundColor Green
Write-Host "  En este equipo:        http://localhost:$Puerto"
if ($ip) { Write-Host "  Desde otros equipos:   http://${ip}:$Puerto" }
Write-Host 'Ingresa con el usuario admin, cambia su contraseña y crea los usuarios del taller.'
Write-Host "Cuando el administrador ya exista, puedes borrar la línea AdminContrasena de $config."
