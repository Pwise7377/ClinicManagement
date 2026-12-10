using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using System.IO;
using System.Runtime.InteropServices;

namespace ClinicManagement.App.Data;

public class ClinicDbContextFactory : IDesignTimeDbContextFactory<ClinicDbContext>
{
    public ClinicDbContext CreateDbContext(string[] args)
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json")
            .Build();

        var connectionString = config.GetConnectionString("Default") 
            ?? throw new InvalidOperationException("Missing connection string 'Default' in appsettings.json");

        var options = new DbContextOptionsBuilder<ClinicDbContext>().UseSqlServer(connectionString).Options;

        return new ClinicDbContext(options);
    }
}