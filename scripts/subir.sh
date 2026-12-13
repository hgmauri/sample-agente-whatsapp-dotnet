#!/usr/bin/env bash
# Sobe o simulador da Meta e o agente. Ctrl+C encerra os dois.
set -e
cd "$(dirname "$0")/.."
dotnet build sample-agente-whatsapp-dotnet.slnx
trap 'kill 0' EXIT
dotnet run --project src/Meta.Simulador --no-build &
dotnet run --project src/WhatsApp.Agente --no-build &
wait
