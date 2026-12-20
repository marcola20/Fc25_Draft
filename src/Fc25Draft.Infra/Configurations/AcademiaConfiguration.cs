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
        b.HasOne(x => x.TreinadorBase).WithMany().HasForeignKey(x => x.TreinadorBaseId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.AuxiliarBase).WithMany().HasForeignKey(x => x.AuxiliarBaseId).OnDelete(DeleteBehavior.SetNull);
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

public class AcademiaCessaoConfiguration : IEntityTypeConfiguration<AcademiaCessao>
{
    public void Configure(EntityTypeBuilder<AcademiaCessao> b)
    {
        b.ToTable("AcademiaCessoes");
        b.HasKey(x => x.CessaoId);
        b.Property(x => x.MotivoFim).HasMaxLength(20);
        b.HasIndex(x => new { x.AcademiaId, x.FimEm });
        b.HasIndex(x => new { x.TimeId, x.FimEm });
        // Um jogador só tem uma cessão aberta.
        b.HasIndex(x => x.PlayerId).IsUnique().HasFilter("\"FimEm\" IS NULL");
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Time).WithMany().HasForeignKey(x => x.TimeId).OnDelete(DeleteBehavior.Cascade);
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
        b.Property(x => x.ValorQuitado).HasColumnType("numeric(18,2)");
        b.Property(x => x.ValorPerdoado).HasColumnType("numeric(18,2)");
        b.Property(x => x.Observacao).HasMaxLength(300);
        // A trava: uma cobrança de cada tipo por academia e temporada.
        b.HasIndex(x => new { x.AcademiaId, x.Tipo, x.Temporada }).IsUnique();
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaDepartamentoConfiguration : IEntityTypeConfiguration<AcademiaDepartamento>
{
    public void Configure(EntityTypeBuilder<AcademiaDepartamento> b)
    {
        b.ToTable("AcademiaDepartamentos");
        b.HasKey(x => x.Id);
        b.Property(x => x.TotalPago).HasColumnType("numeric(18,2)");
        b.HasIndex(x => new { x.AcademiaId, x.Tipo }).IsUnique();
        b.HasOne(x => x.Academia).WithMany(a => a.Departamentos).HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaPotencialConfiguration : IEntityTypeConfiguration<AcademiaPotencial>
{
    public void Configure(EntityTypeBuilder<AcademiaPotencial> b)
    {
        b.ToTable("AcademiaPotenciais");
        b.HasKey(x => x.PlayerId);
        b.Property(x => x.PlayerId).ValueGeneratedNever();
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaPdAtletaConfiguration : IEntityTypeConfiguration<AcademiaPdAtleta>
{
    public void Configure(EntityTypeBuilder<AcademiaPdAtleta> b)
    {
        b.ToTable("AcademiaPdAtletas");
        b.HasKey(x => x.Id);
        b.Property(x => x.Livres).HasMaxLength(120);
        b.Property(x => x.DonosLivres).HasMaxLength(120);
        b.Property(x => x.PotencialMotivo).HasMaxLength(120);
        b.HasIndex(x => new { x.Temporada, x.PlayerId }).IsUnique();
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaPdLancamentoConfiguration : IEntityTypeConfiguration<AcademiaPdLancamento>
{
    public void Configure(EntityTypeBuilder<AcademiaPdLancamento> b)
    {
        b.ToTable("AcademiaPdLancamentos");
        b.HasKey(x => x.Id);
        b.Property(x => x.Atributo).IsRequired().HasMaxLength(40);
        b.Property(x => x.Origem).IsRequired().HasMaxLength(20);
        b.HasIndex(x => new { x.Temporada, x.PlayerId });
    }
}

public class AcademiaPdFechamentoConfiguration : IEntityTypeConfiguration<AcademiaPdFechamento>
{
    public void Configure(EntityTypeBuilder<AcademiaPdFechamento> b)
    {
        b.ToTable("AcademiaPdFechamentos");
        b.HasKey(x => x.Temporada);
        b.Property(x => x.Temporada).ValueGeneratedNever();
    }
}

public class AcademiaPdPrazoConfiguration : IEntityTypeConfiguration<AcademiaPdPrazo>
{
    public void Configure(EntityTypeBuilder<AcademiaPdPrazo> b)
    {
        b.ToTable("AcademiaPdPrazos");
        b.HasKey(x => x.Temporada);
        b.Property(x => x.Temporada).ValueGeneratedNever();
    }
}

public class AcademiaReputacaoConfiguration : IEntityTypeConfiguration<AcademiaReputacao>
{
    public void Configure(EntityTypeBuilder<AcademiaReputacao> b)
    {
        b.ToTable("AcademiaReputacoes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Tipo).IsRequired().HasMaxLength(20);
        b.Property(x => x.Descricao).IsRequired().HasMaxLength(200);
        b.HasIndex(x => new { x.Temporada, x.TeamId });
        // Marco de atleta: uma vez por atleta e tipo (a seleção da temporada, uma vez por atleta e temporada) para cada clube
        // da dupla que administra a academia: os dois ganham o PR.
        b.HasIndex(x => new { x.Tipo, x.PlayerId, x.TeamId }).IsUnique().HasFilter("\"PlayerId\" IS NOT NULL AND \"Tipo\" <> 'SELECAO'");
        b.HasIndex(x => new { x.Tipo, x.PlayerId, x.Temporada, x.TeamId }).IsUnique().HasFilter("\"PlayerId\" IS NOT NULL AND \"Tipo\" = 'SELECAO'");
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaScoutRelatorioConfiguration : IEntityTypeConfiguration<AcademiaScoutRelatorio>
{
    public void Configure(EntityTypeBuilder<AcademiaScoutRelatorio> b)
    {
        b.ToTable("AcademiaScoutRelatorios");
        b.HasKey(x => x.Id);
        b.Property(x => x.Faixa).IsRequired().HasMaxLength(10);
        b.Property(x => x.Origem).IsRequired().HasMaxLength(20);
        b.HasIndex(x => new { x.AcademiaId, x.Temporada });
        b.HasIndex(x => new { x.TeamId, x.PlayerId });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaIndicacaoConfiguration : IEntityTypeConfiguration<AcademiaIndicacao>
{
    public void Configure(EntityTypeBuilder<AcademiaIndicacao> b)
    {
        b.ToTable("AcademiaIndicacoes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).IsRequired().HasMaxLength(12);
        b.Property(x => x.Observacao).HasMaxLength(300);
        b.Property(x => x.Resposta).HasMaxLength(300);
        b.HasIndex(x => new { x.AcademiaId, x.Status });
        // Um jogador só tem uma indicação pendente.
        b.HasIndex(x => x.PlayerId).IsUnique().HasFilter("\"Status\" = 'PENDENTE'");
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaPremiacaoConfiguration : IEntityTypeConfiguration<AcademiaPremiacao>
{
    public void Configure(EntityTypeBuilder<AcademiaPremiacao> b)
    {
        b.ToTable("AcademiaPremiacoes");
        b.HasKey(x => x.Temporada);
        b.Property(x => x.Temporada).ValueGeneratedNever();
        b.Property(x => x.Premio).HasColumnType("numeric(18,2)");
        b.Property(x => x.Resumo).IsRequired().HasMaxLength(400);
    }
}

public class AcademiaProtecaoConfiguration : IEntityTypeConfiguration<AcademiaProtecao>
{
    public void Configure(EntityTypeBuilder<AcademiaProtecao> b)
    {
        b.ToTable("AcademiaProtecoes");
        b.HasKey(x => x.ProtecaoId);
        b.HasIndex(x => new { x.AcademiaId, x.ConsumidaEm });
        b.HasIndex(x => new { x.PlayerId, x.ConsumidaEm });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaCompraFacilitadaConfiguration : IEntityTypeConfiguration<AcademiaCompraFacilitada>
{
    public void Configure(EntityTypeBuilder<AcademiaCompraFacilitada> b)
    {
        b.ToTable("AcademiaComprasFacilitadas");
        b.HasKey(x => x.CompraId);
        b.Property(x => x.ValorReferencia).HasColumnType("numeric(18,2)");
        b.Property(x => x.ValorPago).HasColumnType("numeric(18,2)");
        b.Property(x => x.Multa).HasColumnType("numeric(18,2)");
        b.Property(x => x.Resultado).HasMaxLength(500);
        b.HasIndex(x => new { x.AcademiaId, x.Status });
        b.HasIndex(x => new { x.CompradorId, x.TemporadaMetas });
        b.HasIndex(x => new { x.PlayerId, x.Status });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Comprador).WithMany().HasForeignKey(x => x.CompradorId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AcademiaPropostaConfiguration : IEntityTypeConfiguration<AcademiaProposta>
{
    public void Configure(EntityTypeBuilder<AcademiaProposta> b)
    {
        b.ToTable("AcademiaPropostas");
        b.HasKey(x => x.PropostaId);
        b.Property(x => x.Valor).HasColumnType("numeric(18,2)");
        b.HasIndex(x => new { x.AcademiaId, x.Status });
        b.HasIndex(x => new { x.PlayerId, x.Status });
        b.HasIndex(x => new { x.CompradorId, x.Status });
        b.HasOne(x => x.Academia).WithMany().HasForeignKey(x => x.AcademiaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Comprador).WithMany().HasForeignKey(x => x.CompradorId).OnDelete(DeleteBehavior.Cascade);
    }
}
