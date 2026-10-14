using FluentAssertions;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Tests.Persistence;

public class DatabaseMigrationRunnerTests
{
    [Fact]
    public void SplitBatches_WithoutGo_ReturnsSingleBatch()
    {
        var sql = "CREATE TABLE t (id INT);\nINSERT INTO t VALUES (1);";

        var batches = DatabaseMigrationRunner.SplitBatches(sql).ToList();

        batches.Should().HaveCount(1);
        batches[0].Should().Contain("CREATE TABLE t");
        batches[0].Should().Contain("INSERT INTO t");
    }

    [Fact]
    public void SplitBatches_WithGo_SplitsOnGoLine()
    {
        var sql = "CREATE DATABASE pharmachat;\nGO\nCREATE TABLE t (id INT);";

        var batches = DatabaseMigrationRunner.SplitBatches(sql).ToList();

        batches.Should().HaveCount(2);
        batches[0].Should().Contain("CREATE DATABASE pharmachat");
        batches[0].Should().NotContain("CREATE TABLE t");
        batches[1].Should().Contain("CREATE TABLE t");
    }

    [Theory]
    [InlineData("go")]
    [InlineData("GO")]
    [InlineData("Go")]
    [InlineData("  GO  ")]
    public void SplitBatches_GoIsCaseInsensitiveAndTrimmed(string goLine)
    {
        var sql = $"SELECT 1;\n{goLine}\nSELECT 2;";

        var batches = DatabaseMigrationRunner.SplitBatches(sql).ToList();

        batches.Should().HaveCount(2);
    }

    [Fact]
    public void SplitBatches_GoInsideStringLiteral_IsNotSplit()
    {
        // GO must be on its own line to split — "GO" inside a longer line stays.
        var sql = "INSERT INTO t VALUES ('GO');\nSELECT 'x GO y';";

        var batches = DatabaseMigrationRunner.SplitBatches(sql).ToList();

        batches.Should().HaveCount(1);
    }

    [Fact]
    public void SplitBatches_EmptyInput_ReturnsNoBatches()
    {
        DatabaseMigrationRunner.SplitBatches("").Should().BeEmpty();
        DatabaseMigrationRunner.SplitBatches("\n\n").Should().ContainSingle(b => string.IsNullOrWhiteSpace(b));
    }

    [Fact]
    public void SplitBatches_TrailingContentWithoutGo_IsPreserved()
    {
        var sql = "SELECT 1;\nGO\nSELECT 2;";

        var batches = DatabaseMigrationRunner.SplitBatches(sql).ToList();

        batches.Should().HaveCount(2);
        batches[1].Trim().Should().Be("SELECT 2;");
    }
}
