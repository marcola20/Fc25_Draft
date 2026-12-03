using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class AcademiaConfiguration : IEntityTypeConfiguration<Academia>
{
    public void Configure(EntityTypeBuilder<Academia> b)
    {
        b.ToTable("Academias");
        b.HasKey(x => x.AcademiaId);
        b.Property(x => x.Nome).IsRequired().HasMaxLength(60);
        b.Property(x => x.Saldo).HasColumnType("numeric(18,2)");
        // Uma academia por time da Liga de Base.
        b.HasIndex(x => x.TimeBaseId).IsUnique();
        b.HasOne(x => x.TimeBase).WithMany().HasForeignKey(x => x.TimeBaseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AcademiaConcessaoConfiguration : IEntityTypeConfiguration<AcademiaConcessao>
{
    public void Configure(EntityTypeBuilder<AcademiaConcessao> b)
    {
        b.ToTable("AcademiaConcessoes");
        b.HasKey(x => x.ConcessaoId);
        b.Property(x => x.ValorLance).HasColumnType("numeric(18,2)");
        b.Property(x => x.ValorPago).HasColumnType("numeric(18,2)");
        b.Property(x => x.DescontoPercentual).HasColumnType("numeric(5,4)");
        b.Property(x => x.MotivoEncerramento).HasMaxLength(200);
        b.HasIndex(x => x.AcademiaId);
        b.HasOne(x => x.Academia).WithMany(a => a.Concessoes).HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Administrador).WithMany().HasForeignKey(x => x.AdministradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Parceiro).WithMany().HasForeignKey(x => x.ParceiroId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AcademiaLeilaoConfiguration : IEntityTypeConfiguration<AcademiaLeilao>
{
    public void Configure(EntityTypeBuilder<AcademiaLeilao> b)
    {
        b.ToTable("AcademiaLeiloes");
        b.HasKey(x => x.LeilaoId);
        b.Property(x => x.Resultado).HasMaxLength(500);
        b.HasIndex(x => new { x.AcademiaId, x.Status });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaLanceConfiguration : IEntityTypeConfiguration<AcademiaLance>
{
    public void Configure(EntityTypeBuilder<AcademiaLance> b)
    {
        b.ToTable("AcademiaLances");
        b.HasKey(x => x.LanceId);
        b.Property(x => x.Valor).HasColumnType("numeric(18,2)");
        // Um lance por administrador em cada leilão (trocar o valor substitui).
        b.HasIndex(x => new { x.LeilaoId, x.AdministradorId }).IsUnique();
        b.HasOne(x => x.Leilao).WithMany(l => l.Lances).HasForeignKey(x => x.LeilaoId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Administrador).WithMany().HasForeignKey(x => x.AdministradorId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Parceiro).WithMany().HasForeignKey(x => x.ParceiroId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class AcademiaVinculoConfiguration : IEntityTypeConfiguration<AcademiaVinculo>
{
    public void Configure(EntityTypeBuilder<AcademiaVinculo> b)
    {
        b.ToTable("AcademiaVinculos");
        b.HasKey(x => x.VinculoId);
        b.Property(x => x.MotivoSaida).HasMaxLength(20);
        b.HasIndex(x => new { x.AcademiaId, x.SaidaEm });
        // Um jogador só tem um vínculo aberto (em uma academia por vez).
        b.HasIndex(x => x.PlayerId).IsUnique().HasFilter("\"SaidaEm\" IS NULL");
        b.HasOne(x => x.Academia).WithMany(a => a.Vinculos).HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaEgressoConfiguration : IEntityTypeConfiguration<AcademiaEgresso>
{
    public void Configure(EntityTypeBuilder<AcademiaEgresso> b)
    {
        b.ToTable("AcademiaEgressos");
        b.HasKey(x => x.EgressoId);
        b.Property(x => x.Via).IsRequired().HasMaxLength(10);
        b.Property(x => x.ValorBase).HasColumnType("numeric(18,2)");
        b.Property(x => x.PrimeiraTransferenciaValor).HasColumnType("numeric(18,2)");
        b.HasIndex(x => x.PlayerId).IsUnique();
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AcademiaInfluenciaConfiguration : IEntityTypeConfiguration<AcademiaInfluencia>
{
    public void Configure(EntityTypeBuilder<AcademiaInfluencia> b)
    {
        b.ToTable("AcademiaInfluencias");
        b.HasKey(x => x.Id);
        b.Property(x => x.Caixa).HasColumnType("numeric(18,2)");
        b.HasIndex(x => new { x.Temporada, x.TeamId }).IsUnique();
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaMovimentoConfiguration : IEntityTypeConfiguration<AcademiaMovimento>
{
    public void Configure(EntityTypeBuilder<AcademiaMovimento> b)
    {
        b.ToTable("AcademiaMovimentos");
        b.HasKey(x => x.MovimentoId);
        b.Property(x => x.Valor).HasColumnType("numeric(18,2)");
        b.Property(x => x.Origem).IsRequired().HasMaxLength(40);
        b.Property(x => x.Descricao).IsRequired().HasMaxLength(256);
        b.HasIndex(x => new { x.AcademiaId, x.DataUtc });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaCobrancaConfiguration : IEntityTypeConfiguration<AcademiaCobranca>
{
    public void Configure(EntityTypeBuilder<AcademiaCobranca> b)
    {
        b.ToTable("AcademiaCobrancas");
        b.HasKey(x => x.CobrancaId);
        b.Property(x => x.Tipo).IsRequired().HasMaxLength(20);
        b.Property(x => x.Valor).HasColumnType("numeric(18,2)");
        b.Property(x => x.PagoPelaAcademia).HasColumnType("numeric(18,2)");
        b.Property(x => x.PagoPelosClubes).HasColumnType("numeric(18,2)");
        b.Property(x => x.ValorNaoPago).HasColumnType("numeric(18,2)");
        // A trava: uma cobrança de cada tipo por academia e temporada.
        b.HasIndex(x => new { x.AcademiaId, x.Tipo, x.Temporada }).IsUnique();
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
    }
}
