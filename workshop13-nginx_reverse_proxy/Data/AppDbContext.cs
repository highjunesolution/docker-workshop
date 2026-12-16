using System;
using Microsoft.EntityFrameworkCore;
using workshop13_nginx_reverse_proxy.Models;

namespace workshop13_nginx_reverse_proxy.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options) { }

    public DbSet<Employee> Employees => Set<Employee>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.EmployeeCode).HasMaxLength(20).IsRequired();

            entity.HasIndex(x => x.EmployeeCode).IsUnique();

            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();

            entity.Property(x => x.Department).HasMaxLength(100).IsRequired();

            entity.Property(x => x.Email).HasMaxLength(200);
        });
    }
}
