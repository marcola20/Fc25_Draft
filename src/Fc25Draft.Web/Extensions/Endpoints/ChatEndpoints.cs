using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Interfaces;

namespace Fc25Draft.Web.Extensions.Endpoints;

/// <summary>
/// A fila do chat de dúvidas para o Claude Code responder (a pedido do admin), com o token de admin no Authorization:
///   GET  /api/admin/chat/fila                     perguntas na fila, com os trechos mais parecidos dos textos do site
///   POST /api/admin/chat/fila/{id}/responder      { "resposta": "...", "guardar": true }
///   POST /api/admin/chat/fila/{id}/descartar
/// Passo a passo em docs/chat-de-duvidas.md.
/// </summary>
public static class ChatEndpoints
{
    public sealed record ResponderFilaRequest(string Resposta, bool Guardar = true);

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var chat = app.MapGroup("/admin/chat").RequireAuthorization("AdminOnly");

        chat.MapGet("/fila", async (IChatDuvidasService svc, CancellationToken ct) =>
            Results.Ok(await svc.FilaAsync(ct)));

        chat.MapPost("/fila/{id:guid}/responder", async (Guid id, ResponderFilaRequest corpo, IChatDuvidasService svc, CancellationToken ct) =>
        {
            try
            {
                var respondidas = await svc.ResponderFilaAsync(id, corpo.Resposta, ChatRespostaOrigem.Fila, corpo.Guardar, ct);
                return Results.Ok(new { respondidas });
            }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { message = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
        });

        chat.MapPost("/fila/{id:guid}/descartar", async (Guid id, IChatDuvidasService svc, CancellationToken ct) =>
        {
            await svc.DescartarDaFilaAsync(id, ct);
            return Results.NoContent();
        });

        return app;
    }
}
