# Sobe o simulador da Meta e o agente, cada um em uma janela.
Set-Location (Join-Path $PSScriptRoot "..")
dotnet build sample-agente-whatsapp-dotnet.slnx
foreach ($projeto in "Meta.Simulador", "WhatsApp.Agente") {
    Start-Process dotnet -ArgumentList "run --project src/$projeto --no-build"
}
