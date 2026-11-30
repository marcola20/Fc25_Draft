using Fc25Draft.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fc25Draft.Infra.Configurations;

public class MedicaoNavegadorConfiguration : IEntityTypeConfiguration<MedicaoNavegador>
{
    public void Configure(EntityTypeBuilder<MedicaoNavegador> b)
    {
        b.ToTable("MedicoesNavegador");
        b.HasKey(x => x.Id);
        b.Property(x => x.Pagina).HasMaxLength(80);
        b.Property(x => x.Metrica).HasMaxLength(8);
        b.Property(x => x.Aparelho).HasMaxLength(10);
        b.Property(x => x.Rede).HasMaxLength(8);
        b.HasIndex(x => x.Quando);
    }
}
