using Crawler.Worker.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Worker.Repositories.Configurations;

public class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> builder)
    {
        builder.ToTable("Pages");

        builder.HasKey(page => page.Id);
        builder.Property(page => page.Id).UseIdentityColumn();

        builder.HasOne<CrawlJob>()
            .WithMany()
            .HasForeignKey(page => page.CrawlJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(page => page.Url).IsRequired().HasMaxLength(2048);
        builder.Property(page => page.Depth).IsRequired();
        builder.Property(page => page.DomainLinkRatio).HasPrecision(5, 4);
    }
}
