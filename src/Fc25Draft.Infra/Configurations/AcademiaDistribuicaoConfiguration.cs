using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class AcademiaDistribuicaoConfiguration : IEntityTypeConfiguration<AcademiaDistribuicao>
{
    public void Configure(EntityTypeBuilder<AcademiaDistribuicao> b)
    {
        b.ToTable("AcademiaDistribuicoes");
        b.HasKey(x => x.DistribuicaoId);
        b.Property(x => x.MediaReferencia).HasColumnType("numeric(4,2)");
        b.Property(x => x.PesoDesempenho).HasColumnType("numeric(5,2)");
        b.Property(x => x.LimiteDesempenho).HasColumnType("numeric(5,2)");
        // Uma distribuição por temporada.
        b.HasIndex(x => x.Temporada).IsUnique();
    }
}

public class AcademiaDistribuicaoCotaConfiguration : IEntityTypeConfiguration<AcademiaDistribuicaoCota>
{
    public void Configure(EntityTypeBuilder<AcademiaDistribuicaoCota> b)
    {
        b.ToTable("AcademiaDistribuicaoCotas");
        b.HasKey(x => new { x.DistribuicaoId, x.Categoria, x.Nivel });
        b.HasOne(x => x.Distribuicao).WithMany(d => d.Cotas).HasForeignKey(x => x.DistribuicaoId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaDistribuicaoAtletaConfiguration : IEntityTypeConfiguration<AcademiaDistribuicaoAtleta>
{
    public void Configure(EntityTypeBuilder<AcademiaDistribuicaoAtleta> b)
    {
        b.ToTable("AcademiaDistribuicaoAtletas");
        b.HasKey(x => x.Id);
        b.Property(x => x.Media).HasColumnType("numeric(4,2)");
        b.Property(x => x.Ajuste).HasColumnType("numeric(5,2)");
        b.HasIndex(x => new { x.DistribuicaoId, x.PlayerId }).IsUnique();
        b.HasOne(x => x.Distribuicao).WithMany(d => d.Atletas).HasForeignKey(x => x.DistribuicaoId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.SetNull);
    }
}
