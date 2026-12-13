namespace WhatsApp.Agente;

public sealed record NotificacaoDePedido(int CodigoCliente, int Pedido, string Rastreio);

public sealed record RespostaDoAtendente(string Texto);
