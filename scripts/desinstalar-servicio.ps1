# Quita el servicio de Windows y la regla del firewall. No borra la carpeta del programa
# (con su configuración y fotos) ni la base de datos.
# Ejecutar en PowerShell como administrador:  powershell -ExecutionPolicy Bypass -File desinstalar-servicio.ps1

$ErrorActionPreference = 'Stop'
$servicio = 'InventarioMuebleria'
if (Get-Service $servicio -ErrorAction SilentlyContinue) {
  Stop-Service $servicio -ErrorAction SilentlyContinue
  sc.exe delete $servicio | Out-Null
  Write-Host 'Servicio eliminado.'
}
Remove-NetFirewallRule -DisplayName 'Inventario Mueblería' -ErrorAction SilentlyContinue
Write-Host 'Listo. La carpeta C:\InventarioMuebleria y la base de datos se conservan.'
