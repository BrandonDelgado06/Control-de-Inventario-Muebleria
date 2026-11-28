# Genera la versión para instalar en el taller: compila el frontend dentro de la API y publica
# un ejecutable de Windows que no necesita tener .NET instalado.
#
# Uso (desde la raíz del repositorio):  powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
# Resultado: la carpeta "publicado", lista para copiar al equipo del taller.

param([string]$Salida)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
if (-not $Salida) { $Salida = Join-Path $raiz 'publicado' }

Write-Host '1/3  Compilando el frontend (React)...'
if (-not (Test-Path "$raiz\src\frontend\node_modules")) { npm --prefix "$raiz\src\frontend" ci; if ($LASTEXITCODE) { exit 1 } }
npm --prefix "$raiz\src\frontend" run build   # deja el build en src\backend\Muebleria.Api\wwwroot
if ($LASTEXITCODE) { exit 1 }

Write-Host '2/3  Publicando la API (.NET, win-x64, autocontenida)...'
if (Test-Path $Salida) { Remove-Item $Salida -Recurse -Force }
dotnet publish "$raiz\src\backend\Muebleria.Api" -c Release -r win-x64 --self-contained true -o $Salida
if ($LASTEXITCODE) { exit 1 }

Write-Host '3/3  Agregando los scripts de instalación...'
# La configuración de desarrollo tiene contraseñas de prueba: no viaja al taller.
Remove-Item "$Salida\appsettings.Development.json" -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$Salida\instalacion" | Out-Null
Copy-Item "$raiz\scripts\instalar-servicio.ps1", "$raiz\scripts\desinstalar-servicio.ps1" "$Salida\instalacion"
Copy-Item "$raiz\database\scripts\*.sql" "$Salida\instalacion"
Copy-Item "$raiz\docs\guia-instalacion.md" "$Salida\instalacion"

Write-Host ''
Write-Host "Listo: $Salida" -ForegroundColor Green
Write-Host 'Copia esa carpeta al equipo del taller y sigue docs\guia-instalacion.md.'
