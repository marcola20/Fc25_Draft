using Fc25Draft.Core.Entities;
using Fc25Draft.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class LigaConfiguration : IEntityTypeConfiguration<Liga>
{
    public void Configure(EntityTypeBuilder<Liga> e)
    {
        e.HasKey(x => x.LigaId);
        e.Property(x => x.Nome).IsRequired().HasMaxLength(120);
        e.Property(x => x.TotalRodadas).HasDefaultValue(8);
        e.Property(x => x.Status).HasConversion<int>();
        e.Property(x => x.Tipo).HasConversion<int>().HasDefaultValue(TipoCompetition.Liga);
        e.Property(x => x.Divisao).HasConversion<int?>();
        e.Property(x => x.CriadoEm).IsRequired();

        // Uma Série A e uma Série B por temporada. A Liga de Base (Divisao 3) fica fora: a temporada pode ter
        // uma 2ª edição depois que a 1ª acabou (LigaBaseService).
        e.HasIndex(x => new { x.Temporada, x.Divisao })
            .IsUnique()
            .HasFilter("\"Temporada\" IS NOT NULL AND \"Divisao\" IS NOT NULL AND \"Divisao\" <> 3");
        e.Property(x => x.AtualizadoEm).IsRequired();

        e.HasOne(x => x.Campeao)
            .WithMany()
            .HasForeignKey(x => x.CampeaoTimeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
