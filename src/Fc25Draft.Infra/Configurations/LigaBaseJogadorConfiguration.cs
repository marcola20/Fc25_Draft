using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class LigaBaseJogadorConfiguration : IEntityTypeConfiguration<LigaBaseJogador>
{
    public void Configure(EntityTypeBuilder<LigaBaseJogador> b)
    {
        b.ToTable("LigaBaseJogadores");
        b.HasKey(x => x.Id);
        b.Property(x => x.Papel).IsRequired().HasMaxLength(5);
        // Um jogador joga a liga de base por um time só.
        b.HasIndex(x => new { x.LigaId, x.PlayerId }).IsUnique();
        b.HasIndex(x => new { x.LigaId, x.TimeId });

        b.HasOne(x => x.Liga).WithMany().HasForeignKey(x => x.LigaId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Time).WithMany().HasForeignKey(x => x.TimeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Jogador).WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
    }
}
