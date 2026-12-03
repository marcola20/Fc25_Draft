using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class EscalacaoTravadaConfiguration : IEntityTypeConfiguration<EscalacaoTravada>
{
    public void Configure(EntityTypeBuilder<EscalacaoTravada> b)
    {
        b.ToTable("EscalacoesTravadas");
        b.HasKey(x => x.Id);

        b.HasIndex(x => new { x.PartidaId, x.TimeId }).IsUnique();
        b.HasIndex(x => x.TimeId);
        b.HasIndex(x => x.RodadaId);

        b.HasOne(x => x.Rodada).WithMany().HasForeignKey(x => x.RodadaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Partida).WithMany().HasForeignKey(x => x.PartidaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Time).WithMany().HasForeignKey(x => x.TimeId).OnDelete(DeleteBehavior.Cascade);
    }
}
