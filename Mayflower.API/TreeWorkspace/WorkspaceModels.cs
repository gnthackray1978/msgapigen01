#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Api.DriveExports;

namespace Api.TreeWorkspace;

public record ResearchGroup(int Id,string Name,string Color);
public record CountyCount(string Name,int People);
public sealed record WorkspaceTree(int Id,int ImportId,string ImportName,string Name,int PersonCount,int Cm,
    bool IsActive,string? AncestryLink)
{
    public List<int> GroupIds { get; init; } = new();
    public HashSet<string> FileGroups { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<CountyCount> Counties { get; init; } = new();
    public int LocatedPeople { get; set; }
    public int SegmentCount { get; set; }
}
public record WorkspaceSnapshot(IReadOnlyList<WorkspaceTree> Trees,IReadOnlyList<ResearchGroup> Groups);
public record SegmentInput(int Chromosome,int StartBp,int EndBp,decimal Centimorgans,string GenomeBuild,
    string Side,string Source="",string Notes="");
public record TreeSegment(int Id,int TreeId,string TreeName,int Chromosome,int StartBp,int EndBp,
    decimal Centimorgans,string GenomeBuild,string Side,string Source,string Notes);
public record WorkspaceDetail(IReadOnlyList<TreeSegment> Segments,IReadOnlyList<string> ImportedSegmentNotes,string Notes="");
public record TreeNotes(int TreeId,string Notes);
public record GroupMembership(int TreeId,int GroupId,bool IsMember);

public static class WorkspaceValidation
{
    public const int MaxNotesLength = 10000;
    public static string Notes(string? notes)
    {
        if(notes is null)throw new ExportException("Supply the notes text; use an empty string to clear it.");
        if(notes.Length>MaxNotesLength)throw new ExportException("Tree notes are limited to 10,000 characters.");
        return notes;
    }
    public static (string Name,string Color) Group(string? name,string? color)
    {
        name=name?.Trim();color=color?.Trim();
        if(string.IsNullOrEmpty(name)||name.Length>150||name.Any(char.IsControl))throw new ExportException("Enter a group name of 1–150 characters.");
        if(color is null||!Regex.IsMatch(color,@"\A#[0-9a-fA-F]{6}\z"))throw new ExportException("Choose a six-digit group colour.");
        return(name,color.ToUpperInvariant());
    }
    public static SegmentInput Segment(SegmentInput input)
    {
        var source=(input.Source??"").Trim();var notes=(input.Notes??"").Trim();
        if(input.Chromosome<1||input.Chromosome>23)throw new ExportException("Choose chromosome 1–22 or X.");
        if(!GenomeReference.Lengths.TryGetValue(input.GenomeBuild??"",out var lengths))throw new ExportException("Choose GRCh37 or GRCh38. Builds are not converted automatically.");
        if(input.StartBp<0||input.EndBp<=input.StartBp||input.EndBp>lengths[input.Chromosome-1])
            throw new ExportException("Enter start and end positions in bp, within the selected chromosome and genome build; end must follow start.");
        if(input.Centimorgans<=0||input.Centimorgans>999999.999m||decimal.Round(input.Centimorgans,3)!=input.Centimorgans)
            throw new ExportException("Shared cM must be positive, with at most three decimal places.");
        if(input.Side is not ("Unassigned" or "Maternal" or "Paternal"))throw new ExportException("Choose Unassigned, Maternal or Paternal.");
        if(source.Length>200||notes.Length>1000)throw new ExportException("Source is limited to 200 characters and notes to 1,000 characters.");
        return input with { Source=source,Notes=notes };
    }
}

public static class GenomeReference
{
    // UCSC reference sequence lengths; chromosome order is 1..22,X. No build conversion is inferred.
    // https://hgdownload.soe.ucsc.edu/goldenPath/hg19/bigZips/hg19.chrom.sizes
    // https://hgdownload.soe.ucsc.edu/goldenPath/hg38/bigZips/hg38.chrom.sizes
    public static readonly IReadOnlyDictionary<string,int[]> Lengths = new Dictionary<string,int[]> {
        ["GRCh37"]=new[]{249250621,243199373,198022430,191154276,180915260,171115067,159138663,146364022,141213431,135534747,135006516,133851895,115169878,107349540,102531392,90354753,81195210,78077248,59128983,63025520,48129895,51304566,155270560},
        ["GRCh38"]=new[]{248956422,242193529,198295559,190214555,181538259,170805979,159345973,145138636,138394717,133797422,135086622,133275309,114364328,107043718,101991189,90338345,83257441,80373285,58617616,64444167,46709983,50818468,156040895}
    };
}
