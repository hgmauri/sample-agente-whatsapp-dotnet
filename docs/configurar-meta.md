# Configurando a WhatsApp Cloud API na Meta

Passo a passo para sair do simulador e falar com o WhatsApp de verdade. As telas da Meta mudam com frequência: os nomes abaixo são os conceitos, e a documentação oficial é a referência final.

## 1. Portfólio empresarial

- Crie (ou use) um portfólio empresarial no Meta Business Suite.
- Faça a **verificação da empresa** (CNPJ e documentos). Sem ela, o limite de mensagens iniciadas pela empresa fica baixo.

## 2. App no Meta for Developers

- Em developers.facebook.com, crie um app do tipo **Business** e adicione o produto **WhatsApp**.
- A Meta cria um **número de teste**. Ele envia mensagens para até 5 números que você cadastrar. É o suficiente para validar a integração.
- Anote o **Phone Number ID** (não é o telefone) e o **WhatsApp Business Account ID** na tela de configuração da API.

## 3. Token de acesso

- O token da tela de configuração expira em 24 horas. Serve só para o primeiro teste.
- Em produção, crie um **System User** nas configurações do portfólio, dê acesso ao app e à conta do WhatsApp, e gere um token com as permissões `whatsapp_business_messaging` e `whatsapp_business_management`.
- Guarde o token no **Key Vault**. Nunca no `appsettings.json` nem no repositório.

## 4. Webhook

- O agente precisa de uma URL pública com HTTPS. Em desenvolvimento:

  ```bash
  # Dev Tunnels (Visual Studio / CLI da Microsoft)
  devtunnel host -p 5500 --allow-anonymous

  # ou ngrok
  ngrok http 5500
  ```

- Em **WhatsApp > Configuração**, informe a URL `https://<seu-endereco>/webhook` e o **Verify Token** (o mesmo de `WhatsApp:VerifyToken`).
- Assine o campo **messages**. Ele traz mensagens recebidas, status de entrega e avisos de troca de número e de BSUID.
- Copie o **App Secret** (Configurações do app > Básico) para `WhatsApp:AppSecret`. É com ele que o agente valida a assinatura `X-Hub-Signature-256` de cada webhook.

## 5. Número de produção

- Adicione o número da empresa e aguarde a aprovação do **nome de exibição**.
- Se o número já está no app WhatsApp Business, veja se o cadastro oferece a opção de coexistência (app e API no mesmo número). Caso contrário, o número precisa sair do app antes de ser registrado na API.

## 6. Forma de pagamento

- Cadastre uma forma de pagamento na conta do WhatsApp. Templates de marketing, utilidade e autenticação são cobrados por mensagem entregue.
- Desde 1º de outubro de 2026, mensagens de serviço (respostas dentro da janela de 24 horas) também são cobradas, com uma franquia de 1.000 por mês por número. Sem forma de pagamento, a Meta deixa de entregar as mensagens cobradas.
- No Brasil, empresas e provedores com faturamento no país podem ter a conta em reais (BRL) desde julho de 2026.

## 7. Templates

- Crie os templates no WhatsApp Manager e aguarde a aprovação. Veja o exemplo em [`template-pedido_enviado.md`](template-pedido_enviado.md).
- Sem template aprovado, a empresa não consegue iniciar conversa nem falar com quem não escreveu nas últimas 24 horas.

## 8. Configuração do agente

```bash
cd src/WhatsApp.Agente
dotnet user-secrets init
dotnet user-secrets set "WhatsApp:GraphUrl" "https://graph.facebook.com/"
dotnet user-secrets set "WhatsApp:VersaoDaApi" "v27.0"
dotnet user-secrets set "WhatsApp:PhoneNumberId" "<phone-number-id>"
dotnet user-secrets set "WhatsApp:AccessToken" "<token-do-system-user>"
dotnet user-secrets set "WhatsApp:AppSecret" "<app-secret>"
dotnet user-secrets set "WhatsApp:VerifyToken" "<texto-que-voce-escolheu>"

# Modelo no Microsoft Foundry (az login; papel Azure AI User no recurso)
dotnet user-secrets set "Foundry:Endpoint" "https://<seu-recurso>.services.ai.azure.com/"
dotnet user-secrets set "Foundry:Deployment" "gpt-5.4-mini"
dotnet user-secrets set "Foundry:DeploymentTranscricao" "<deployment-de-transcricao>"
```

## 9. Antes de ir para produção

- [ ] Agente com escopo de negócio. A política do WhatsApp Business proíbe chatbots de IA de uso geral desde 15 de janeiro de 2026.
- [ ] Caminho para atendimento humano (a política exige) e comando para sair das notificações.
- [ ] Contatos chaveados pelo BSUID, com o telefone como atributo opcional.
- [ ] Fila (Azure Service Bus com sessões por contato) e estado em banco (Redis, Cosmos DB ou PostgreSQL), não em memória.
- [ ] Monitoramento dos status `failed` e da qualidade do número no WhatsApp Manager.
- [ ] Versão da Graph API fixada e com data marcada para atualização.
