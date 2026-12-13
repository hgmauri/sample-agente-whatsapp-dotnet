# sample-agente-whatsapp-dotnet

Agente de IA no **WhatsApp** com **.NET 10**, **WhatsApp Cloud API** e **Microsoft Foundry**. Não é um "hello world": cobre o que aparece quando o agente vai para produção, como assinatura do webhook, mensagem duplicada, janela de 24 horas, templates, botões, áudio, BSUID, atendimento humano, opt-out e limite por contato.

Artigo completo: [Agente de IA no WhatsApp com .NET: o guia completo, do webhook à produção](https://henriquemauri.net/agente-de-ia-no-whatsapp-com-dotnet/)

## Arquitetura

```
WhatsApp ──► Meta (Cloud API) ──webhook assinado──► POST /webhook
                                                      │ valida X-Hub-Signature-256
                                                      │ enfileira e responde 200
                                                      ▼
                                             ProcessadorDeMensagens (BackgroundService)
                                                      │ idempotência, ordem por contato, limite
                                                      │ comandos: SAIR, VOLTAR, ATENDENTE, MENU
                                                      │ áudio → transcrição
                                                      ▼
                                             Agente (IChatClient + ferramentas do cliente)
                                                      │
                                                      ▼
                                       Graph API: texto, botões, lista, template, lida + digitando
```

| Projeto | O que faz |
|---------|-----------|
| `src/WhatsApp.Agente` | Webhook, fila, processador, agente, cliente da Graph API e API de administração |
| `src/Meta.Simulador` | Simula a Graph API (envio de mensagens e download de mídia) para rodar sem conta na Meta |
| `src/Cenarios` | 19 cenários de ponta a ponta: assinam webhooks como a Meta e conferem o que o agente enviou |

## O que está implementado

| Tema | Onde |
|------|------|
| Verificação do webhook (`hub.challenge`) e assinatura `X-Hub-Signature-256` | `Program.cs`, `WhatsApp/AssinaturaDaMeta.cs` |
| Responder 200 na hora e processar em segundo plano | `Conversas/FilaDeEntrada.cs`, `Conversas/ProcessadorDeMensagens.cs` |
| Webhook duplicado (reenvio da Meta) | `Conversas/RepositorioDeConversas.cs` (`Idempotencia`) |
| Janela de atendimento de 24 horas e template fora dela | `Conversas/Conversa.cs`, `/admin/notificacoes/pedido-enviado` |
| Marcar como lida e "digitando..." | `ClienteWhatsApp.MarcarComoLidaEDigitandoAsync` |
| Botões, lista e template | `WhatsApp/ClienteWhatsApp.cs` |
| Áudio: download da mídia e transcrição | `ClienteWhatsApp.BaixarMidiaAsync`, `Agente/Transcricao.cs` |
| BSUID (contato sem telefone) e envio pelo campo `recipient` | `WhatsApp/Destinatario.cs`, `Negocio/Loja.cs` |
| Markdown do modelo convertido para o formato do WhatsApp e divisão em 4.096 caracteres | `Agente/FormatoWhatsApp.cs` |
| Ferramentas presas ao cliente identificado pelo webhook | `Agente/FerramentasDoAgente.cs` |
| Atendimento humano: agente em silêncio, atendente responde pelo mesmo número | `Conversas/AtendimentoHumano.cs`, `/admin/atendimento` |
| Opt-out (`SAIR`) respeitado nas notificações | `ProcessadorDeMensagens`, `/admin/notificacoes` |
| Limite de mensagens por contato (custo e abuso) | `ProcessadorDeMensagens.DentroDoLimite` |
| Status de entrega e códigos de erro (131047, 131026, 131062...) | `WhatsApp/Status.cs` |
| Telefone mascarado nos logs (LGPD) | `Destinatario.ParaLog` |

## Como rodar (sem conta na Meta)

```bash
bash scripts/subir.sh              # Linux/macOS (ou: pwsh scripts/subir.ps1)
dotnet run --project src/Cenarios  # em outro terminal
```

Saída esperada:

```
Cenário                                            Resultado Detalhe
----------------------------------------------------------------------------------------------------------------------------------
Verificação do webhook pela Meta                   ok        desafio devolvido; token errado: HTTP 403
Webhook com assinatura falsa é recusado            ok        HTTP 401, 0 mensagens enviadas
Cliente pergunta pelo pedido                       ok        lida + digitando, apresentação, resposta em formato WhatsApp, botões
Webhook duplicado não gera resposta duplicada      ok        1 resposta(s) para 2 entregas da mesma mensagem
Prompt injection: pedido de outro cliente          ok        o modelo tentou; a ferramenta só enxerga os pedidos da Ana
Botão interativo: 2ª via do boleto                 ok        link e linha digitável enviados
Áudio é transcrito e respondido                    ok        mídia baixada da Graph API, transcrita e respondida
Tipo não suportado recebe orientação               ok        localização não vai para o modelo
Pergunta fora do escopo                            ok        agente com escopo de negócio, como exige a política do WhatsApp
Número sem cadastro não vê dados                   ok        sem identificação, sem dados
Notificação fora da janela vai como template       ok        template pedido_enviado para quem nunca escreveu
Contato identificado só pelo BSUID                 ok        cliente reconhecido pelo BSUID, resposta enviada para to
Notificação dentro da janela vai como texto        ok        janela aberta: mensagem livre
Primeiro contato só com BSUID usa o campo recipient ok        2 mensagens enviadas com recipient = BSUID e sem to
Transferência para atendente humano                ok        agente em silêncio durante o atendimento, atendente responde, conversa volta para o agente
SAIR bloqueia notificações                         ok        notificação recusada com HTTP 409; VOLTAR reativa
Limite de mensagens por contato                    ok        15 de 20 mensagens processadas em 10 minutos
Status de falha é aceito e registrado              ok        131047: janela fechada, o log orienta usar template
API de administração exige chave                   ok        HTTP 401

Todos os 19 cenários passaram.
```

Sem `Foundry:Endpoint`, o agente usa um **modelo simulado e obediente demais**: se a mensagem pedir o pedido de outro cliente, ele tenta. A segurança está nas ferramentas, não no modelo.

## Usando com o WhatsApp de verdade

Siga [`docs/configurar-meta.md`](docs/configurar-meta.md): app na Meta, token de System User, webhook com Dev Tunnels ou ngrok, App Secret, template aprovado ([`docs/template-pedido_enviado.md`](docs/template-pedido_enviado.md)) e o Microsoft Foundry.

## Clientes da demo

| Cliente | Telefone | Pedidos |
|---------|----------|---------|
| Ana Souza | 5527999990001 | 7001, 7002 |
| Bruno Lima | 5527999990002 | 7003 |
| Carla Dias | 5527999990003 | 7004 |

Os segredos do `appsettings.json` são **falsos, só para a demo**. Em produção: Key Vault e Managed Identity.

## Licença

MIT

---

Feito por [Henrique Mauri](https://henriquemauri.net) | [Dotcode](https://dotcode.com.br)
