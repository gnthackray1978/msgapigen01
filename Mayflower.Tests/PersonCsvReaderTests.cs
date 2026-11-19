using System.Text;
using MSGSharedData.Data.Imports;
using Xunit;

namespace Mayflower.Tests;

public class PersonCsvReaderTests
{
    private const string Header = "PersonId,Forename,Surname,FatherId,MotherId,BirthYear,BirthLocation,Lat,Long,SubTreeName,CmAmount,Lineage,SegInfo,Source,SubGroup\r\n";

    private static MemoryStream Csv(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task ReadsExampleAndMapsMissingCoordinatesAndBirthYear()
    {
        using var stream = Csv(Header + "2,Thomas,Allpress,515,2107,1723,\"Fenstanton, Huntingdonshire\",,,George William Thackray,,,,,\r\n");
        var rows = new List<FTMContextNet.Domain.Entities.Persistent.Cache.FTMPersonView>();
        await foreach (var row in PersonCsvReader.ReadAsync(stream)) rows.Add(row);
        var person = Assert.Single(rows);
        Assert.Equal(2, person.PersonId);
        Assert.Equal(1723, person.YearStart);
        Assert.Equal(1723, person.YearEnd);
        Assert.Equal("Fenstanton, Huntingdonshire", person.Location);
        Assert.Equal("George William Thackray", person.Origin);
        Assert.Null(person.SubTreeName);
        Assert.Equal(0, person.Lat);
        Assert.False(person.LocationsCached);
    }

    [Fact]
    public async Task ReadsEscapedQuotesNewlinesAndInvariantCoordinates()
    {
        using var stream = Csv(Header + "1,\"Anne \"\"Nancy\"\"\",Smith,0,,1800,\"First\r\nSecond\",52.12,-0.23,Tree,,,,,");
        await foreach (var row in PersonCsvReader.ReadAsync(stream))
        {
            Assert.Equal("Anne \"Nancy\"", row.FirstName);
            Assert.Equal("First\r\nSecond", row.Location);
            Assert.Equal(52.12m, row.Lat);
            Assert.Equal(-0.23m, row.Lng);
            Assert.True(row.LocationsCached);
        }
    }

    [Theory]
    [InlineData("0,Anne,Smith,0,0,1800,London,,,Tree,,,,,")]
    [InlineData("1,Anne,Smith,0,0,invalid,London,,,Tree,,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,91,,Tree,,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,,,Tree")]
    [InlineData("1,\"Anne,Smith,0,0,1800,London,,,Tree,,,,,")]
    public async Task RejectsInvalidRecords(string record)
    {
        using var stream = Csv(Header + record);
        await Assert.ThrowsAsync<CsvImportException>(async () =>
        {
            await foreach (var _ in PersonCsvReader.ReadAsync(stream)) { }
        });
    }

    [Fact]
    public async Task RejectsMetadataOver100Characters()
    {
        using var stream = Csv(Header + "1,Anne,Smith,0,0,1800,London,,," + new string('x', 101) + ",,,,,");
        await Assert.ThrowsAsync<CsvImportException>(async () =>
        {
            await foreach (var _ in PersonCsvReader.ReadAsync(stream)) { }
        });
    }

    [Fact]
    public async Task RejectsOversizedRecord()
    {
        using var stream = Csv(Header + "1,\"" + new string('x', 65536));
        await Assert.ThrowsAsync<CsvImportException>(async () =>
        {
            await foreach (var _ in PersonCsvReader.ReadAsync(stream)) { }
        });
    }

    [Theory]
    [InlineData("12.3456", "12.3456")]
    [InlineData("0", "0")]
    [InlineData("", null)]
    public async Task ReadsOptionalCmAmount(string input, string? expected)
    {
        using var stream = Csv(Header + $"1,Anne,Smith,0,0,1800,London,,,Tree,{input},,,,");
        await foreach (var row in PersonCsvReader.ReadAsync(stream))
        {
            Assert.Equal(expected == null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), row.CmAmount);
            Assert.Equal("Tree", row.Origin);
        }
    }

    [Theory]
    [InlineData("1,Anne,Smith,0,0,1800,London,,,Tree,-1,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,,,Tree,1.00001,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,,,Tree,100000000,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,,,Tree,abc,,,,")]
    [InlineData("1,Anne,Smith,0,0,1800,London,52,,Tree,,,,,")]
    public async Task RejectsInvalidMetadataAndIncompleteCoordinates(string record)
    {
        using var stream = Csv(Header + record);
        await Assert.ThrowsAsync<CsvImportException>(async () =>
        {
            await foreach (var _ in PersonCsvReader.ReadAsync(stream)) { }
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AllowsEmptySubTreeNameAndOtherOptionalFields(string tree)
    {
        using var stream = Csv(Header + string.Join(",", new[]
        {
            "1", "", "", "", "", "", "", "", "", tree, "", "", "", "", ""
        }));
        var rows = new List<FTMContextNet.Domain.Entities.Persistent.Cache.FTMPersonView>();
        await foreach (var row in PersonCsvReader.ReadAsync(stream)) rows.Add(row);
        var person = Assert.Single(rows);
        Assert.Null(person.SubTreeName);
        Assert.Equal("", person.Origin);
        Assert.Equal("", person.Lineage);
        Assert.Equal("", person.SegInfo);
        Assert.Equal("", person.Source);
        Assert.Equal("", person.SubGroup);
        Assert.Null(person.CmAmount);
    }

    [Fact]
    public async Task HandlesUtf8BomAndSmallAsyncChunksWithoutSynchronousReads()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Header +
            "1,\"Ann \"\"É\"\"\",Smith,0,0,1800,\"First\r\nSecond\",,,Tree,,,,,\r\n")).ToArray();
        using var stream = new AsyncOnlyStream(bytes);
        var count = 0;
        await foreach (var row in PersonCsvReader.ReadAsync(stream))
        {
            count++;
            Assert.Equal("Ann \"É\"", row.FirstName);
            Assert.Equal("First\r\nSecond", row.Location);
        }
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task HonoursCancellation()
    {
        using var stream = Csv(Header);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in PersonCsvReader.ReadAsync(stream, cancellation.Token)) { }
        });
    }

    private sealed class AsyncOnlyStream : Stream
    {
        private readonly MemoryStream _inner;
        public AsyncOnlyStream(byte[] bytes) => _inner = new MemoryStream(bytes);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous reads forbidden.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer[..Math.Min(3, buffer.Length)], cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _inner.ReadAsync(buffer, offset, Math.Min(3, count), cancellationToken);
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) _inner.Dispose(); base.Dispose(disposing); }
    }
}
