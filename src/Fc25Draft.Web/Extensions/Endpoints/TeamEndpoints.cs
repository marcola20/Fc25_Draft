using Fc25Draft.Core.Enums;
using Fc25Draft.Web.Security;
using Fc25Draft.Core.DTOs;
using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Exceptions;
using Fc25Draft.Core.Interfaces;
using Fc25Draft.Core.Utilities;
using Fc25Draft.Infra.Data;
using Fc25Draft.Infra.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Fc25Draft.Web.Extensions.Endpoints
{
    public static class TeamEndpoints
    {
        public static IEndpointRouteBuilder MapTeamEndpoints(this IEndpointRouteBuilder api)
        {
            var teamsApi = api.MapGroup("/teams");

            teamsApi.MapGet(string.Empty, async (
                DraftDbContext db,
                string? q,
                int page = 1,
                int pageSize = 10,
                CancellationToken ct = default) =>
            {
                var currentPage = page < 1 ? 1 : page;
                var currentPageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);

                // Times da liga de base ficam fora das listas de times (só vitrine do draft).
                var query = db.Teams.AsNoTracking().SemBase();

                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pattern = $"%{q.Trim()}%";
                    query = query.Where(t =>
                        EF.Functions.Like(t.TeamName, pattern) ||
                        (t.OwnerName != null && EF.Functions.Like(t.OwnerName, pattern)));
                }

                var total = await query.CountAsync(ct);

                var items = await query
                    .OrderBy(t => t.TeamName)
                    .Skip((currentPage - 1) * currentPageSize)
                    .Take(currentPageSize)
                    .Select(t => new TeamListItemDto(
                        t.TeamId,
                        t.TeamName,
                        t.OwnerName,
                        t.Roster.Count,
                        t.AuxiliarName))
                    .ToListAsync(ct);

                return Results.Ok(new PagedResult<TeamListItemDto>(items, total, currentPage, currentPageSize));
            });

            // O caixa dos times é segredo: só o administrador principal recebe o valor;
            // para os outros vai zerado (a lista de times continua servindo).
            teamsApi.MapGet("/budgets", async (DraftDbContext db, HttpContext httpContext, CancellationToken ct = default) =>
            {
                var veCaixa = httpContext.User.IsInRole("AdminPrincipal");
                var items = await db.Teams
                    .AsNoTracking()
                    .SemBase()
                    .OrderBy(t => t.TeamName)
                    .Select(t => new TeamBudgetDto(
                        t.TeamId,
                        t.TeamName,
                        t.OwnerName,
                        veCaixa ? t.Budget : 0m))
                    .ToListAsync(ct);

                return Results.Ok(items);
            });

            teamsApi.MapGet("/{id:guid}", async (DraftDbContext db, Guid id, HttpContext httpContext, CancellationToken ct = default) =>
            {
                var team = await db.Teams
                    .AsNoTracking()
                    .Where(t => t.TeamId == id)
                    .Select(t => new
                    {
                        t.TeamId,
                        t.TeamName,
                        t.OwnerName,
                        t.AuxiliarName,
                        Jogadores = t.Roster.Count,
                        t.Budget,
                        t.QuickSellCount,
                        t.TransferCount,
                        t.LoanCount
                    })
                    .FirstOrDefaultAsync(ct);

                if (team is null) return Results.NotFound();

                // O time não tem token: o que aparece é o token de quem está no comando hoje.
                var includeToken = httpContext.User.IsInRole("Admin");
                var noComando = includeToken
                    ? await db.TreinadorPassagens.AsNoTracking()
                        .Where(p => p.TimeId == id && p.Ate == null)
                        .Select(p => new { p.Papel, p.Treinador.Token })
                        .ToListAsync(ct)
                    : new();

                var teamToken = noComando.FirstOrDefault(p => p.Papel == PapelTreinador.Treinador)?.Token ?? string.Empty;
                // Até dois auxiliares: os tokens vêm juntos, separados por vírgula.
                var auxTokens = noComando.Where(p => p.Papel == PapelTreinador.Auxiliar).Select(p => p.Token).ToList();
                var auxToken = auxTokens.Count == 0 ? null : string.Join(", ", auxTokens);
                // O caixa é segredo: só o próprio time (pelo token) e o administrador principal recebem.
                var veCaixa = httpContext.User.IsInRole("AdminPrincipal")
                    || httpContext.User.FindFirst("TeamId")?.Value == id.ToString();
                var budgetFormatado = veCaixa
                    ? string.Format(new System.Globalization.CultureInfo("pt-BR"), "{0:C}", team.Budget)
                    : string.Empty;

                var dto = new TeamDetailsDto(team.TeamId, team.TeamName, team.OwnerName, teamToken, team.Jogadores, budgetFormatado, team.QuickSellCount, team.TransferCount, team.AuxiliarName, auxToken, team.LoanCount);
                return Results.Ok(dto);
            });

            teamsApi.MapGet("/me", async (DraftDbContext db, HttpContext httpContext, CancellationToken ct) =>
            {
                var token = httpContext.Request.Headers["X-Team-Token"].FirstOrDefault();
                if (string.IsNullOrWhiteSpace(token))
                    return Results.Json(new { message = "Token obrigatório." }, statusCode: StatusCodes.Status401Unauthorized);

                var acesso = await db.AcessoPorTokenAsync(token, ct);
                var identity = acesso is null
                    ? null
                    : new TeamIdentityDto(acesso.TimeId, acesso.TimeNome, acesso.Nome,
                        acesso.Papel == PapelTreinador.Auxiliar ? "auxiliar" : "treinador");

                if (identity is null)
                    return Results.Json(new { message = "Token inválido." }, statusCode: StatusCodes.Status403Forbidden);

                return Results.Ok(identity);
            });

            teamsApi.MapGet("/roster", async (DraftDbContext db, CancellationToken ct) =>
            {
                var roster = await db.Teams
                    .AsNoTracking()
                    .SemBase()
                    .OrderBy(t => t.TeamName)
                    .Select(t => new TeamRosterDto(
                        t.TeamId,
                        t.TeamName,
                        t.OwnerName,
                        t.Roster
                            .OrderBy(r => r.Player.Name)
                            .Select(r => new TeamRosterPlayerDto(
                                r.Player.PlayerGuid,
                                r.PlayerId,
                                r.Player.PositionId,
                                r.Player.Name,
                                r.Player.Position.Name,
                                r.Player.Overall,
                                r.Player.Age,
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => p.PickedAtUtc).FirstOrDefault(),
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => (int?)p.RoundNumber).FirstOrDefault(),
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => (int?)p.PickInRound).FirstOrDefault(),
                                r.AskingPrice,
                                db.Emprestimos
                                    .Where(e => e.PlayerId == r.PlayerId && e.Status == EmprestimoStatus.Ativo)
                                    .Select(e => e.DonoTeam.TeamName)
                                    .FirstOrDefault()))
                            .ToList(),
                        t.AuxiliarName))
                    .ToListAsync(ct);

                return Results.Ok(roster);
            });

            teamsApi.MapGet("/{id:guid}/roster", async (DraftDbContext db, Guid id, bool? escalacao, CancellationToken ct) =>
            {
                var roster = await db.Teams
                    .AsNoTracking()
                    .Where(t => t.TeamId == id)
                    .Select(t => new TeamRosterDto(
                        t.TeamId,
                        t.TeamName,
                        t.OwnerName,
                        t.Roster
                            .OrderBy(r => r.Player.Name)
                            .Select(r => new TeamRosterPlayerDto(
                                r.Player.PlayerGuid,
                                r.PlayerId,
                                r.Player.PositionId,
                                r.Player.Name,
                                r.Player.Position.Name,
                                r.Player.Overall,
                                r.Player.Age,
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => p.PickedAtUtc).FirstOrDefault(),
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => (int?)p.RoundNumber).FirstOrDefault(),
                                db.DraftPicks.Where(p => p.PlayerId == r.PlayerId).Select(p => (int?)p.PickInRound).FirstOrDefault(),
                                r.AskingPrice,
                                db.Emprestimos
                                    .Where(e => e.PlayerId == r.PlayerId && e.Status == EmprestimoStatus.Ativo)
                                    .Select(e => e.DonoTeam.TeamName)
                                    .FirstOrDefault())
                            { NumeroCamisa = r.NumeroCamisa })
                            .ToList(),
                        t.AuxiliarName))
                    .FirstOrDefaultAsync(ct);

                if (roster is null) return Results.NotFound();

                // Time da Liga de Base de uma academia: o elenco são os vínculos abertos da academia.
                if (await db.AcademiaDoTimeAsync(id, ct) is Guid academiaId)
                    roster = roster with
                    {
                        Jogadores = await db.ElencoDaAcademia(academiaId)
                            .AsNoTracking()
                            .OrderBy(p => p.Name)
                            .Select(p => new TeamRosterPlayerDto(p.PlayerGuid, p.PlayerId, p.PositionId, p.Name, p.Position.Name,
                                p.Overall, p.Age, null, null, null, null, null))
                            .ToListAsync(ct)
                    };

                // Para escalar (clube): sai quem desceu para a base da academia, entra quem subiu da academia.
                else if (escalacao == true)
                {
                    var descidos = await db.DescidosDoClube(id).ToListAsync(ct);
                    var subidos = await db.SubidosParaOClube(id).ToListAsync(ct);
                    if (descidos.Count > 0 || subidos.Count > 0)
                    {
                        var deAcademia = await db.Players.AsNoTracking()
                            .Where(p => subidos.Contains(p.PlayerId))
                            .Select(p => new TeamRosterPlayerDto(p.PlayerGuid, p.PlayerId, p.PositionId, p.Name, p.Position.Name,
                                p.Overall, p.Age, null, null, null, null,
                                db.AcademiaVinculos.Where(v => v.PlayerId == p.PlayerId && v.SaidaEm == null)
                                    .Select(v => "Academia " + v.Academia.Nome).FirstOrDefault()))
                            .ToListAsync(ct);
                        roster = roster with
                        {
                            Jogadores = roster.Jogadores.Where(j => !descidos.Contains(j.PlayerId)).Concat(deAcademia).ToList()
                        };
                    }
                }

                // Overall em cada posição (a escalação mostra o do lugar onde o jogador foi posto).
                var ids = roster.Jogadores.Select(j => j.PlayerId).ToList();
                var atributos = await db.PlayerAtributos
                    .AsNoTracking()
                    .Where(a => ids.Contains(a.PlayerId) && a.PosicaoPes != null)
                    .ToDictionaryAsync(a => a.PlayerId, ct);
                if (atributos.Count > 0)
                    roster = roster with
                    {
                        Jogadores = roster.Jogadores
                            .Select(j => atributos.TryGetValue(j.PlayerId, out var a)
                                ? j with { OverallPorPosicao = OverallPes.PorPosicaoDoSite(AtributosPes.ParaDto(a)) }
                                : j)
                            .ToList()
                    };

                return Results.Ok(roster);
            });

            var lineupsApi = teamsApi.MapGroup("/{teamId:guid}/lineups");

            lineupsApi.MapGet(string.Empty, async (
                Guid teamId,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    var lineups = await lineupService.GetLineupsAsync(teamId, ct);
                    return Results.Ok(lineups);
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Get not found {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Get invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Get unexpected error for team {TeamId}", teamId);
                    return Results.Json(new { message = "Não foi possível carregar as escalações." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            lineupsApi.MapPost(string.Empty, async (
                Guid teamId,
                TeamLineupSaveRequestDto request,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    var result = await lineupService.CreateLineupAsync(teamId, request, ct);
                    return Results.Ok(result);
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Create team not found {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Create invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Create unexpected error for team {TeamId}", teamId);
                    return Results.Json(new { message = "Não foi possível salvar a escalação." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            lineupsApi.MapPut("/{lineupId:guid}", async (
                Guid teamId,
                Guid lineupId,
                TeamLineupSaveRequestDto request,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    var result = await lineupService.UpdateLineupAsync(teamId, lineupId, request, ct);
                    return Results.Ok(result);
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Update not found {TeamId}/{LineupId}", teamId, lineupId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Update invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Update unexpected error for team {TeamId} lineup {LineupId}", teamId, lineupId);
                    return Results.Json(new { message = "Não foi possível salvar a escalação." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            lineupsApi.MapDelete("/{lineupId:guid}", async (
                Guid teamId,
                Guid lineupId,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    await lineupService.DeleteLineupAsync(teamId, lineupId, ct);
                    return Results.Ok(new OperationResultDto(true, "Escalação excluída com sucesso."));
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Delete not found {TeamId}/{LineupId}", teamId, lineupId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Delete invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Delete unexpected error for team {TeamId} lineup {LineupId}", teamId, lineupId);
                    return Results.Json(new { message = "Não foi possível excluir a escalação." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            lineupsApi.MapPost("/{lineupId:guid}/activate", async (
                Guid teamId,
                Guid lineupId,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    await lineupService.SetActiveLineupAsync(teamId, lineupId, ct);
                    return Results.Ok(new OperationResultDto(true, "Escalação definida como ativa."));
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Activate not found {TeamId}/{LineupId}", teamId, lineupId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Activate invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Activate unexpected error for team {TeamId} lineup {LineupId}", teamId, lineupId);
                    return Results.Json(new { message = "Não foi possível ativar a escalação." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            lineupsApi.MapPost("/{lineupId:guid}/duplicate", async (
                Guid teamId,
                Guid lineupId,
                HttpContext httpContext,
                DraftDbContext db,
                ITeamLineupService lineupService,
                ILoggerFactory loggerFactory,
                CancellationToken ct) =>
            {
                var logger = loggerFactory.CreateLogger("TeamLineupsEndpoints");

                var authorizationResult = await EnsureTeamLineupAccessAsync(db, httpContext, teamId, ct);
                if (authorizationResult is not null)
                {
                    return authorizationResult;
                }

                try
                {
                    var result = await lineupService.DuplicateLineupAsync(teamId, lineupId, ct);
                    return Results.Ok(result);
                }
                catch (KeyNotFoundException ex)
                {
                    logger.LogWarning(ex, "Lineups:Duplicate not found {TeamId}/{LineupId}", teamId, lineupId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogWarning(ex, "Lineups:Duplicate invalid request for team {TeamId}", teamId);
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lineups:Duplicate unexpected error for team {TeamId} lineup {LineupId}", teamId, lineupId);
                    return Results.Json(new { message = "Não foi possível duplicar a escalação." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            teamsApi.MapPost("/{teamId:guid}/quick-sell/{playerId:guid}", async (
                Guid teamId,
                Guid playerId,
                HttpContext httpContext,
                ITeamQuickSellService quickSellService,
                CancellationToken ct) =>
            {
                if (teamId == Guid.Empty || playerId == Guid.Empty)
                    return Results.Json(new { message = "Parâmetros inválidos." }, statusCode: StatusCodes.Status400BadRequest);
                

                var token = httpContext.Request.Headers["X-Team-Token"].FirstOrDefault();
                if (string.IsNullOrWhiteSpace(token))
                    return Results.Json(new { message = "Token obrigatório." }, statusCode: StatusCodes.Status401Unauthorized);

                var normalizedToken = token.Trim();
                if (string.IsNullOrWhiteSpace(normalizedToken))
                    return Results.Json(new { message = "Parâmetros inválidos." }, statusCode: StatusCodes.Status400BadRequest);

                try
                {
                    var result = await quickSellService.QuickSellAsync(teamId, playerId, normalizedToken, ct);
                    return Results.Ok(result);
                }
                catch (QuickSellException ex)
                {
                    return Results.Json(new { message = ex.Message }, statusCode: ex.StatusCode);
                }
                catch (KeyNotFoundException ex)
                {
                    return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status404NotFound);
                }
                catch
                {
                    return Results.Json(new { message = "Erro interno no servidor." }, statusCode: StatusCodes.Status500InternalServerError);
                }
            });

            teamsApi.MapGet("/export/json", async (DraftDbContext db, CancellationToken ct) =>
            {
                var roster = await db.Teams
                    .AsNoTracking()
                    .SemBase()
                    .OrderBy(t => t.TeamName)
                    .Select(t => new
                    {
                        t.TeamName,
                        t.OwnerName,
                        Jogadores = t.Roster
                            .OrderBy(r => r.Player.Name)
                            .Select(r => new
                            {
                                r.Player.Name,
                                Posicao = r.Player.Position.Name,
                                r.Player.Overall,
                                r.Player.Age
                            })
                            .ToList()
                    })
                    .ToListAsync(ct);

                var json = JsonSerializer.Serialize(roster, new JsonSerializerOptions { WriteIndented = true });
                return Results.File(Encoding.UTF8.GetBytes(json), "application/json", "times.json");
            });

            // ADMIN
            var adminTeamsApi = api.MapGroup("/admin/teams").RequireArea(AreaAdmin.Times);

            adminTeamsApi.MapPost(string.Empty, async (ITeamService teamService, TeamCreateDto dto) =>
            {
                try
                {
                    var id = await teamService.CreateAsync(dto);
                    return Results.Created($"/api/teams/{id}", new { id });
                }
                catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
                catch (InvalidOperationException ex) { return Results.BadRequest(new { message = ex.Message }); }
            });

            adminTeamsApi.MapPut("/{id:guid}", async (ITeamService teamService, Guid id, TeamUpdateDto dto) =>
            {
                try
                {
                    await teamService.UpdateAsync(id, dto);
                    return Results.NoContent();
                }
                catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
                catch (InvalidOperationException ex) { return Results.BadRequest(new { message = ex.Message }); }
                catch (KeyNotFoundException) { return Results.NotFound(); }
            });

            adminTeamsApi.MapDelete("/{id:guid}", async (ITeamService teamService, Guid id) =>
            {
                try
                {
                    await teamService.DeleteAsync(id);
                    return Results.NoContent();
                }
                catch (KeyNotFoundException) { return Results.NotFound(); }
                catch (InvalidOperationException ex) { return Results.BadRequest(new { message = ex.Message }); }
            });

            // O ajuste de caixa fica na tela de Negociações.
            api.MapGroup("/admin/teams").RequireArea(AreaAdmin.Mercado).MapPost("/adjust-budget", async (
                HttpContext httpContext,
                AdminAdjustBudgetRequestDto request,
                AdminTransferService adminTransferService,
                CancellationToken ct) =>
            {
                if (request is null) return Results.BadRequest(new { message = "Payload inválido." });
                if (request.TeamId == Guid.Empty) return Results.BadRequest(new { message = "TeamId é obrigatório." });
                if (request.Delta == 0m) return Results.BadRequest(new { message = "O ajuste deve ser diferente de zero." });

                if (!EndpointHelpers.TryGetAdminToken(httpContext, out var adminToken, out var errorResult))
                    return errorResult!;

                try
                {
                    await adminTransferService.AdjustBudgetAsync(adminToken!, request.TeamId, request.Delta, request.Reason, ct);
                    return Results.Ok(new { message = "Orçamento ajustado com sucesso." });
                }
                catch (AdminForbiddenException ex) { return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status403Forbidden); }
                catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
                catch (KeyNotFoundException ex) { return Results.NotFound(new { message = ex.Message }); }
            });

        return api;
    }

    private static async Task<IResult?> EnsureTeamLineupAccessAsync(
        DraftDbContext db,
        HttpContext httpContext,
        Guid teamId,
        CancellationToken ct)
    {
        if (httpContext.User?.IsInRole("Admin") == true
            || httpContext.User?.HasClaim(AdminTokenAuthenticationHandler.ClaimDeArea, nameof(AreaAdmin.Sistema)) == true)
        {
            return null;
        }

        if (teamId == Guid.Empty)
        {
            return Results.Json(new { message = "Time inválido." }, statusCode: StatusCodes.Status400BadRequest);
        }

        var token = httpContext.Request.Headers["X-Team-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.Json(new { message = "Token do time obrigatório." }, statusCode: StatusCodes.Status401Unauthorized);
        }

        var existe = await db.Teams.AsNoTracking().AnyAsync(t => t.TeamId == teamId, ct);
        if (!existe)
        {
            return Results.Json(new { message = "Time não encontrado." }, statusCode: StatusCodes.Status404NotFound);
        }

        // O clube manda na própria escalação; os donos de uma academia mandam também na do time da base dela.
        if (!await db.TokenComandaAsync(token, teamId, ct) && !await db.TokenComandaTimeBaseAsync(token, teamId, ct))
        {
            return Results.Json(new { message = "Token do time inválido." }, statusCode: StatusCodes.Status403Forbidden);
        }

        return null;
    }
}
}
