using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class ColetivaConfigConfiguration : IEntityTypeConfiguration<ColetivaConfig>
{
    public void Configure(EntityTypeBuilder<ColetivaConfig> b)
    {
        b.ToTable("ColetivaConfig");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
    }
}

public class ColetivaPerguntaConfiguration : IEntityTypeConfiguration<ColetivaPergunta>
{
    public void Configure(EntityTypeBuilder<ColetivaPergunta> b)
    {
        b.ToTable("ColetivaPerguntas");
        b.HasKey(x => x.PerguntaId);
        b.Property(x => x.Texto).HasMaxLength(Coletivas.TamanhoDaPergunta).IsRequired();
    }
}

public class ColetivaConfiguration : IEntityTypeConfiguration<Coletiva>
{
    public void Configure(EntityTypeBuilder<Coletiva> b)
    {
        b.ToTable("Coletivas");
        b.HasKey(x => x.ColetivaId);

        // Uma por clube e jogo: a checagem roda de minuto em minuto e não pode abrir duas.
        b.HasIndex(x => new { x.PartidaId, x.TimeId }).IsUnique();

        b.HasOne(x => x.Partida).WithMany().HasForeignKey(x => x.PartidaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Time).WithMany().HasForeignKey(x => x.TimeId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Tecnico).WithMany().HasForeignKey(x => x.TecnicoId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Treinador).WithMany().HasForeignKey(x => x.TreinadorId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class ColetivaItemConfiguration : IEntityTypeConfiguration<ColetivaItem>
{
    public void Configure(EntityTypeBuilder<ColetivaItem> b)
    {
        b.ToTable("ColetivaItens");
        b.HasKey(x => x.ItemId);
        b.Property(x => x.Pergunta).HasMaxLength(500).IsRequired();
        b.Property(x => x.Resposta).HasMaxLength(500);

        b.HasOne(x => x.Coletiva).WithMany(c => c.Itens).HasForeignKey(x => x.ColetivaId).OnDelete(DeleteBehavior.Cascade);
        // Apagar a pergunta do banco não apaga o que já foi respondido.
        b.HasOne(x => x.Origem).WithMany().HasForeignKey(x => x.PerguntaId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class ColetivaVotoConfiguration : IEntityTypeConfiguration<ColetivaVoto>
{
    public void Configure(EntityTypeBuilder<ColetivaVoto> b)
    {
        b.ToTable("ColetivaVotos");
        // Um voto por pessoa na rodada.
        b.HasKey(x => new { x.RodadaId, x.TreinadorId });

        b.HasOne(x => x.Rodada).WithMany().HasForeignKey(x => x.RodadaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Treinador).WithMany().HasForeignKey(x => x.TreinadorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ColetivaFraseConfiguration : IEntityTypeConfiguration<ColetivaFrase>
{
    public void Configure(EntityTypeBuilder<ColetivaFrase> b)
    {
        b.ToTable("ColetivaFrases");
        b.HasKey(x => x.RodadaId);

        b.HasOne(x => x.Rodada).WithMany().HasForeignKey(x => x.RodadaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.SetNull);
    }
}
