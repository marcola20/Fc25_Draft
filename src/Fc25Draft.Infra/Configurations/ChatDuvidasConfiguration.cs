using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class ChatTrechoConfiguration : IEntityTypeConfiguration<ChatTrecho>
{
    public void Configure(EntityTypeBuilder<ChatTrecho> b)
    {
        b.ToTable("ChatTrechos");
        b.HasKey(x => x.ChatTrechoId);
        b.Property(x => x.Fonte).HasMaxLength(120);
        b.Property(x => x.Titulo).HasMaxLength(200);
        b.Property(x => x.Link).HasMaxLength(200);
        b.Property(x => x.Hash).HasMaxLength(64);
        b.HasIndex(x => x.Hash).IsUnique();
    }
}

public class ChatRespostaConfiguration : IEntityTypeConfiguration<ChatResposta>
{
    public void Configure(EntityTypeBuilder<ChatResposta> b)
    {
        b.ToTable("ChatRespostas");
        b.HasKey(x => x.ChatRespostaId);
        b.Property(x => x.Pergunta).HasMaxLength(500);
        b.Property(x => x.PerguntaNormalizada).HasMaxLength(500);
        b.HasIndex(x => new { x.Situacao, x.PerguntaNormalizada });
    }
}

public class ChatPerguntaConfiguration : IEntityTypeConfiguration<ChatPergunta>
{
    public void Configure(EntityTypeBuilder<ChatPergunta> b)
    {
        b.ToTable("ChatPerguntas");
        b.HasKey(x => x.ChatPerguntaId);
        b.Property(x => x.Texto).HasMaxLength(500);

        b.HasIndex(x => new { x.TreinadorId, x.CriadoEm });
        b.HasIndex(x => x.Situacao);

        b.HasOne(x => x.Treinador).WithMany().HasForeignKey(x => x.TreinadorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.ChatResposta).WithMany().HasForeignKey(x => x.ChatRespostaId).OnDelete(DeleteBehavior.SetNull);
    }
}
