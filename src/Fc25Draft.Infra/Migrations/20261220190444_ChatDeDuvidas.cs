using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fc25Draft.Infra.Migrations
{
    /// <inheritdoc />
    public partial class ChatDeDuvidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChatRespostas",
                columns: table => new
                {
                    ChatRespostaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Pergunta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PerguntaNormalizada = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Resposta = table.Column<string>(type: "text", nullable: false),
                    Vetor = table.Column<float[]>(type: "real[]", nullable: true),
                    TrechosUsados = table.Column<string>(type: "text", nullable: false),
                    Fontes = table.Column<string>(type: "text", nullable: false),
                    Origem = table.Column<int>(type: "integer", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Usos = table.Column<int>(type: "integer", nullable: false),
                    Positivos = table.Column<int>(type: "integer", nullable: false),
                    Negativos = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatRespostas", x => x.ChatRespostaId);
                });

            migrationBuilder.CreateTable(
                name: "ChatTrechos",
                columns: table => new
                {
                    ChatTrechoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fonte = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Link = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Data = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Vetor = table.Column<float[]>(type: "real[]", nullable: true),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatTrechos", x => x.ChatTrechoId);
                });

            migrationBuilder.CreateTable(
                name: "ChatPerguntas",
                columns: table => new
                {
                    ChatPerguntaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TreinadorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Texto = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Resposta = table.Column<string>(type: "text", nullable: true),
                    Fontes = table.Column<string>(type: "text", nullable: false),
                    ChatRespostaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Motivo = table.Column<int>(type: "integer", nullable: false),
                    DaMemoria = table.Column<bool>(type: "boolean", nullable: false),
                    UsouIA = table.Column<bool>(type: "boolean", nullable: false),
                    AoVivo = table.Column<bool>(type: "boolean", nullable: false),
                    Voto = table.Column<int>(type: "integer", nullable: true),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RespondidaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    VistaEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatPerguntas", x => x.ChatPerguntaId);
                    table.ForeignKey(
                        name: "FK_ChatPerguntas_ChatRespostas_ChatRespostaId",
                        column: x => x.ChatRespostaId,
                        principalTable: "ChatRespostas",
                        principalColumn: "ChatRespostaId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ChatPerguntas_Treinadores_TreinadorId",
                        column: x => x.TreinadorId,
                        principalTable: "Treinadores",
                        principalColumn: "TreinadorId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatPerguntas_ChatRespostaId",
                table: "ChatPerguntas",
                column: "ChatRespostaId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatPerguntas_Situacao",
                table: "ChatPerguntas",
                column: "Situacao");

            migrationBuilder.CreateIndex(
                name: "IX_ChatPerguntas_TreinadorId_CriadoEm",
                table: "ChatPerguntas",
                columns: new[] { "TreinadorId", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatRespostas_Situacao_PerguntaNormalizada",
                table: "ChatRespostas",
                columns: new[] { "Situacao", "PerguntaNormalizada" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatTrechos_Hash",
                table: "ChatTrechos",
                column: "Hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChatPerguntas");

            migrationBuilder.DropTable(
                name: "ChatTrechos");

            migrationBuilder.DropTable(
                name: "ChatRespostas");
        }
    }
}
