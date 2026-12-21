using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace LibraryManager.Tests;

public sealed class ProjectArtifactTests
{
    [Theory]
    [InlineData("src/LibraryManager.App/App.xaml")]
    [InlineData("src/LibraryManager.App/MainWindow.xaml")]
    public void WpfXaml_IsWellFormed(string relativePath)
    {
        var path = Path.Combine(GetRepositoryRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
        var document = XDocument.Load(path);
        Assert.NotNull(document.Root);
    }

    [Fact]
    public void SqlSchemaAndEfMigration_DeclareTheSameDomainTables()
    {
        var root = GetRepositoryRoot();
        var schema = File.ReadAllText(Path.Combine(root, "database", "schema.sql"));
        var migrationDirectory = Path.Combine(root, "src", "LibraryManager.Infrastructure", "Migrations");
        var migrationFile = Directory.GetFiles(migrationDirectory, "*_InitialCreate.cs").Single();
        var migration = File.ReadAllText(migrationFile);
        var expectedTables = new[] { "authors", "genres", "books", "book_authors", "readers", "loans", "reservations", "audit_entries" };

        foreach (var table in expectedTables)
            Assert.Contains($"CREATE TABLE {table}", schema, StringComparison.OrdinalIgnoreCase);

        var migrationTables = Regex.Matches(migration, "migrationBuilder\\.CreateTable\\(\\s*name: \\\"([^\\\"]+)\\\"")
            .Select(match => match.Groups[1].Value)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expectedTables.OrderBy(name => name, StringComparer.Ordinal), migrationTables);
        Assert.Contains("WHERE returned_on IS NULL", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE cancelled_at IS NULL AND fulfilled_at IS NULL", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("filter: \"returned_on IS NULL\"", migration, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("filter: \"cancelled_at IS NULL AND fulfilled_at IS NULL\"", migration, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlSchemaAndEfMigration_UseMatchingTableNamesAndChecks()
    {
        var root = GetRepositoryRoot();
        var schema = File.ReadAllText(Path.Combine(root, "database", "schema.sql"));
        var migrationPath = Directory.GetFiles(Path.Combine(root, "src", "LibraryManager.Infrastructure", "Migrations"), "*_InitialCreate.cs").Single();
        var migration = File.ReadAllText(migrationPath);

        Assert.Contains("total_copies > 0", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("published_year IS NULL OR published_year BETWEEN 1 AND 9999", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("due_on > checked_out_on", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ck_books_total_copies_positive", migration, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ck_books_published_year", migration, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ck_loans_due_after_checkout", migration, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "LibraryManager.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the solution root from the test output folder.");
    }
}
