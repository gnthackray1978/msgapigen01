using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using ConfigHelper;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using FTMContextNet.Domain.ExtensionMethods;
using LoggingLib;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;
using Mayflower.Core.Domain.Entities.Persistent.Places;

namespace FTMContextNet.Data;

public partial class AzurePersistedCacheContext : DbContext, IPersistedCacheContext
{

    private IMSGConfigHelper? _configuration;
    private IMSGConfigHelper _configObj
    {
        get => _configuration ?? throw new InvalidOperationException("This operation requires application configuration.");
        set => _configuration = value;
    }
    private IAzureDBHelpers? _configuredDbHelpers;
    private IAzureDBHelpers _azureDbHelpers => _configuredDbHelpers
        ?? throw new InvalidOperationException("Bulk operations require database helpers.");

    private Ilog? _logger { get; set; }

    public AzurePersistedCacheContext(IAzureDBHelpers azureDbHelpers, IMSGConfigHelper config, Ilog ilog)
    {
        _configObj = config;
        _logger = ilog;
        _configuredDbHelpers = azureDbHelpers;
    }

    public AzurePersistedCacheContext(DbContextOptions<AzurePersistedCacheContext> options)
        : base(options)
    {
    }

    public static AzurePersistedCacheContext Create(IAzureDBHelpers azureDbHelpers, IMSGConfigHelper imsgConfigHelper, Ilog logger)
    {
        return new AzurePersistedCacheContext(azureDbHelpers, imsgConfigHelper, logger);
    }

    #region tables

    public virtual DbSet<PersonOrigins> PersonOrigins { get; set; }
    public virtual DbSet<TreeRecord> TreeRecord { get; set; }
    public virtual DbSet<TreeGroups> TreeGroups { get; set; }
    public virtual DbSet<TreeRecordMapGroup> TreeRecordMapGroup { get; set; }
    public virtual DbSet<DupeEntry> DupeEntries { get; set; }
    public virtual DbSet<FTMPersonView> FTMPersonView { get; set; }
    public virtual DbSet<Relationships> Relationships { get; set; }

    public virtual DbSet<TreeImport> TreeImport { get; set; }

    public virtual DbSet<IgnoreList> IgnoreList { get; set; }

    #endregion

    #region writes

    public int BulkInsertMarriages(int importId, int userId, List<Relationships> marriages)
    {
    //    var connectionString = this.Database.GetConnectionString();

        var nextId = _azureDbHelpers.GetNextId("Relationships");
        
        var dt = _azureDbHelpers.CreateDataTable( "select top 1 * from dna.Relationships");



        int idx = nextId;

        foreach (var row in marriages)
        {
            row.Id = idx;
            row.ImportId = importId;
            row.UserId = userId;
            idx++;
        }

        foreach (var row in marriages)
        {
            dt.Rows.Add(row.Id,
                row.GroomId,
                row.BrideId,
                row.Notes,
                row.DateStr,
                row.Year,
                row.Location,
                row.Origin,
                row.ImportId,
                row.UserId
            );

            idx++;
        }

        using var copy = new SqlBulkCopy(_configObj.MSGGenDB01);

        copy.DestinationTableName = "dna.Relationships";
        copy.BulkCopyTimeout = 600;
        copy.ColumnMappings.Add("Id", "Id");
        copy.ColumnMappings.Add("GroomId", "GroomId");
        copy.ColumnMappings.Add("BrideId", "BrideId");
        copy.ColumnMappings.Add("Notes", "Notes");
        copy.ColumnMappings.Add("DateStr", "DateStr");
        copy.ColumnMappings.Add("Year", "Year");
        copy.ColumnMappings.Add("Location", "Location");
        copy.ColumnMappings.Add("Origin", "Origin");
        copy.ColumnMappings.Add("ImportId", "ImportId");
        copy.ColumnMappings.Add("UserId", "UserId");
        copy.WriteToServer(dt);

        return 1;
    }
    
    public int BulkInsertFTMPersonView(int importId, int userId, List<FTMPersonView> ftmPersonViews)
    {
    //    var connectionString = this.Database.GetConnectionString();

        var nextId = _azureDbHelpers.GetNextId("FTMPersonView");

        var dt = _azureDbHelpers.CreateDataTable( "SELECT TOP 1 * FROM dna.FTMPersonView");
        
        int idx = nextId;

        foreach (var row in ftmPersonViews)
        {
            row.Id = row.PersonId;
            row.ImportId = importId;
            row.UserId = userId;
            idx++;
        }


        foreach (var row in ftmPersonViews)
        {
            var dataRow = dt.NewRow();
            dataRow["Id"] = (object?)row.Id ?? DBNull.Value;
            dataRow["FirstName"] = (object?)row.FirstName ?? DBNull.Value;
            dataRow["Surname"] = (object?)row.Surname ?? DBNull.Value;
            dataRow["YearStart"] = (object?)row.YearStart ?? DBNull.Value;
            dataRow["YearEnd"] = (object?)row.YearEnd ?? DBNull.Value;
            dataRow["Location"] = (object?)row.Location ?? DBNull.Value;
            dataRow["Lat"] = (object?)row.Lat ?? DBNull.Value;
            dataRow["Lng"] = (object?)row.Lng ?? DBNull.Value;
            dataRow["AltLocationDesc"] = (object?)row.AltLocationDesc ?? DBNull.Value;
            dataRow["AltLocation"] = (object?)row.AltLocation ?? DBNull.Value;
            dataRow["AltLat"] = (object?)row.AltLat ?? DBNull.Value;
            dataRow["AltLong"] = (object?)row.AltLong ?? DBNull.Value;
            dataRow["Origin"] = (object?)row.Origin.Trim() ?? DBNull.Value;
            dataRow["PersonId"] = (object?)row.PersonId ?? DBNull.Value;
            dataRow["FatherId"] = (object?)row.FatherId ?? DBNull.Value;
            dataRow["MotherId"] = (object?)row.MotherId ?? DBNull.Value;
            dataRow["DirectAncestor"] = (object?)row.DirectAncestor ?? DBNull.Value;
            dataRow["LocationsCached"] = (object?)row.LocationsCached ?? DBNull.Value;
            dataRow["ImportId"] = (object?)row.ImportId ?? DBNull.Value;
            dataRow["RootPerson"] = (object?)row.RootPerson ?? DBNull.Value;
            dataRow["LinkNode"] = (object?)row.LinkNode ?? DBNull.Value;
            dataRow["UserId"] = (object?)row.UserId ?? DBNull.Value;
            dataRow["LinkedLocations"] = (object?)row.LinkedLocations ?? DBNull.Value;
            dataRow["SubTreeName"] = (object?)row.SubTreeName ?? DBNull.Value;
            dataRow["Lineage"] = (object?)row.Lineage ?? DBNull.Value;
            dataRow["SegInfo"] = (object?)row.SegInfo ?? DBNull.Value;
            dataRow["Source"] = (object?)row.Source ?? DBNull.Value;
            dataRow["SubGroup"] = (object?)row.SubGroup ?? DBNull.Value;
            dataRow["CmAmount"] = (object?)row.CmAmount ?? DBNull.Value;
            dt.Rows.Add(dataRow);
            
        }


        using var copy = new SqlBulkCopy(_configObj.MSGGenDB01);

        copy.DestinationTableName = "dna.FTMPersonView";
        copy.BulkCopyTimeout = 600;
        copy.ColumnMappings.Add("Id", "ID");
        copy.ColumnMappings.Add("FirstName", "FirstName");
        copy.ColumnMappings.Add("SubTreeName", "SubTreeName");
        copy.ColumnMappings.Add("Lineage", "Lineage");
        copy.ColumnMappings.Add("SegInfo", "SegInfo");
        copy.ColumnMappings.Add("Source", "Source");
        copy.ColumnMappings.Add("SubGroup", "SubGroup");
        copy.ColumnMappings.Add("CmAmount", "CmAmount");
        copy.ColumnMappings.Add("Surname", "Surname");
        copy.ColumnMappings.Add("YearStart", "YearStart");
        copy.ColumnMappings.Add("YearEnd", "YearEnd");
        copy.ColumnMappings.Add("Location", "Location");
        copy.ColumnMappings.Add("Lat", "Lat");
        copy.ColumnMappings.Add("Lng", "Lng");
        copy.ColumnMappings.Add("AltLocationDesc", "AltLocationDesc");
        copy.ColumnMappings.Add("AltLocation", "AltLocation");
        copy.ColumnMappings.Add("AltLat", "AltLat");
        copy.ColumnMappings.Add("AltLong", "AltLong");
        copy.ColumnMappings.Add("Origin", "Origin");
        copy.ColumnMappings.Add("PersonId", "PersonId");
        copy.ColumnMappings.Add("FatherId", "FatherId");
        copy.ColumnMappings.Add("MotherId", "MotherId");
        copy.ColumnMappings.Add("DirectAncestor", "DirectAncestor");
        copy.ColumnMappings.Add("LocationsCached", "LocationsCached");
        copy.ColumnMappings.Add("ImportId", "ImportId");
        copy.ColumnMappings.Add("RootPerson", "RootPerson");
        copy.ColumnMappings.Add("LinkNode", "LinkNode");
        copy.ColumnMappings.Add("UserId", "UserId");
        copy.ColumnMappings.Add("LinkedLocations", "LinkedLocations");
        copy.WriteToServer(dt);

        return 1;
    }
    
    public void BulkUpdatePersonLocations(List<PlaceLocationDto> dataset, int importId, int userId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(importId);
        ArgumentOutOfRangeException.ThrowIfNegative(userId);
        var updates = dataset.Where(row => row.UpdateBirthCoordinates || row.UpdateAltCoordinates).ToList();
        if (updates.Count == 0) return;

        using var connection = new SqlConnection(_configObj.MSGGenDB01);
        connection.Open();

        // Connection-local staging prevents concurrent users/imports from sharing update rows.
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (0) [Id], [Lat] AS [BirthLat], [Lng] AS [BirthLong], [AltLat], [AltLong],
                CAST(0 AS bit) AS [UpdateBirthCoordinates], CAST(0 AS bit) AS [UpdateAltCoordinates]
            INTO #PersonLocationUpdates FROM [DNA].[FTMPersonView];
            """;
        command.ExecuteNonQuery();

        using var dt = new DataTable { Locale = CultureInfo.InvariantCulture };
        command.CommandText = "SELECT TOP (0) * FROM #PersonLocationUpdates;";
        using (var reader = command.ExecuteReader()) dt.Load(reader);

        foreach (var row in updates)
        {
            dt.Rows.Add(row.Id,
                row.UpdateBirthCoordinates ? row.BirthLat : "0", row.UpdateBirthCoordinates ? row.BirthLong : "0",
                row.UpdateAltCoordinates ? row.AltLat : "0", row.UpdateAltCoordinates ? row.AltLong : "0",
                row.UpdateBirthCoordinates, row.UpdateAltCoordinates);
        }

        using (SqlBulkCopy bulkcopy = new SqlBulkCopy(connection))
        {
            bulkcopy.BulkCopyTimeout = 660;
            bulkcopy.DestinationTableName = "#PersonLocationUpdates";
            bulkcopy.ColumnMappings.Add("Id", "Id");
            bulkcopy.ColumnMappings.Add("BirthLat", "BirthLat");
            bulkcopy.ColumnMappings.Add("BirthLong", "BirthLong");
            bulkcopy.ColumnMappings.Add("AltLat", "AltLat");
            bulkcopy.ColumnMappings.Add("AltLong", "AltLong");
            bulkcopy.ColumnMappings.Add("UpdateBirthCoordinates", "UpdateBirthCoordinates");
            bulkcopy.ColumnMappings.Add("UpdateAltCoordinates", "UpdateAltCoordinates");

            bulkcopy.WriteToServer(dt);
        }

        command.CommandTimeout = 300;
        command.CommandText = """
            UPDATE person
            SET [Lat] = CASE WHEN eligible.[Birth] = 1 THEN staged.[BirthLat] ELSE person.[Lat] END,
                [Lng] = CASE WHEN eligible.[Birth] = 1 THEN staged.[BirthLong] ELSE person.[Lng] END,
                [AltLat] = CASE WHEN eligible.[Alternate] = 1 THEN staged.[AltLat] ELSE person.[AltLat] END,
                [AltLong] = CASE WHEN eligible.[Alternate] = 1 THEN staged.[AltLong] ELSE person.[AltLong] END,
                [LocationsCached] = CASE WHEN eligible.[Birth] = 1 THEN 1 ELSE person.[LocationsCached] END
            FROM [DNA].[FTMPersonView] AS person
            JOIN #PersonLocationUpdates AS staged ON person.[Id] = staged.[Id]
            CROSS APPLY (SELECT
                CASE WHEN staged.[UpdateBirthCoordinates] = 1 AND person.[LocationsCached] = 0
                    AND person.[Lat] = 0 AND person.[Lng] = 0 THEN 1 ELSE 0 END AS [Birth],
                CASE WHEN staged.[UpdateAltCoordinates] = 1 AND person.[AltLat] = 0 AND person.[AltLong] = 0
                    THEN 1 ELSE 0 END AS [Alternate]) AS eligible
            WHERE person.[ImportId] = @importId AND person.[UserId] = @userId
                AND (eligible.[Birth] = 1 OR eligible.[Alternate] = 1);
            """;
        command.Parameters.Add("@importId", SqlDbType.Int).Value = importId;
        command.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
        command.ExecuteNonQuery();
    }

    public void ClearTable()
    {
        using var connection = new SqlConnection(_configObj.MSGGenDB01);

        using SqlCommand command = new SqlCommand("", connection);

        connection.Open();

        try
        {
            command.CommandType = CommandType.Text;
            
            command.CommandText = "DELETE FROM [dbo].[__TempLocationUpdate];";
            command.ExecuteNonQuery();
        }
        catch (Exception)
        {
            // Handle exception properly
        }
        finally
        {
            connection.Close();
        }
    }

    public void UpdatePersonLocations(int personId, string lng, string lat, string altLng, string altLat)
    {
      //  var connectionString = this.Database.GetDbConnection().ConnectionString;

        using var connection = new SqlConnection(_configObj.MSGGenDB01);

        var command = connection.CreateCommand();
        command.CommandText = "UPDATE dna.FTMPersonView SET BirthLat = @BirthLat, BirthLong = @BirthLong, AltLat = @AltLat, AltLong = @AltLong WHERE Id = @Id";

        connection.Open();

        using var transaction = connection.BeginTransaction();

        command.Transaction = transaction;
        command.Prepare();

        command.Parameters.Add(new SqlParameter { ParameterName = "@Id", Value = personId });
        command.Parameters.Add(new SqlParameter { ParameterName = "@BirthLat", Value = lat });
        command.Parameters.Add(new SqlParameter { ParameterName = "@BirthLong", Value = lng });
        command.Parameters.Add(new SqlParameter { ParameterName = "@AltLat", Value = altLat });
        command.Parameters.Add(new SqlParameter { ParameterName = "@AltLong", Value = altLng });

        command.ExecuteNonQuery();

        transaction.Commit();
       
    }

    public bool ImportExistsInPersons(int importId)
    {
        throw new System.NotImplementedException();
    }

    public int BulkInsertPersonOrigins(int userId, List<PersonOrigins> origins)
    {
     //   var connectionString = this.Database.GetDbConnection().ConnectionString;

        var nextId = _azureDbHelpers.GetNextId("PersonOrigins");

        var dt = _azureDbHelpers.CreateDataTable( "SELECT TOP 1 * FROM dna.PersonOrigins");


        int idx = nextId;
        

        foreach (var row in origins)
        {
            row.Id = idx;
            row.UserId = userId;
            idx++;
        }


        foreach (var row in origins)
        {
            dt.Rows.Add(row.Id,
                row.PersonId,
                row.Origin,
                row.DirectAncestor,
                row.ImportId,
                row.UserId
            );

            idx++;
        }
        // new SqlConnection(_configObj.MSGGenDB01);
        using var copy = new SqlBulkCopy(_configObj.MSGGenDB01);

        copy.DestinationTableName = "dna.PersonOrigins";
        copy.BulkCopyTimeout = 600;
        copy.ColumnMappings.Add("Id", "Id");
        copy.ColumnMappings.Add("PersonId", "PersonId");
        copy.ColumnMappings.Add("Origin", "Origin");
        copy.ColumnMappings.Add("DirectAncestor", "DirectAncestor");
        copy.ColumnMappings.Add("ImportId", "ImportId");
        copy.ColumnMappings.Add("UserId", "UserId");
        copy.WriteToServer(dt);

        return 1;
    }

    public int BulkInsertTreeRecord(int userId, List<TreeRecord> treeRecords)
    {
        if (treeRecords.Count <= 0) return 0;

        int idx = 0;

        if(TreeRecord.Any())
            idx = TreeRecord.Max(m=>m.Id) + 1;

        foreach (var tr in treeRecords)
        {
            tr.Id = idx;
            tr.UserId = userId;
            idx++;
        }

        this.TreeRecord.AddRange(treeRecords);

        return this.SaveChanges();
    }

    public int InsertGroups(int id, string groupName, int importId, int userId)
    {
        var con = this.Database.GetDbConnection();

        var command = con.CreateCommand();
        command.CommandText = "INSERT INTO dna.TreeGroups(Id, GroupName,ImportId, UserId) VALUES (@Id,@GroupName,@ImportId,@UserId);";
         
        if(con.State != ConnectionState.Open)
            con.Open();

        using var transaction = con.BeginTransaction();

        command.Transaction = transaction;
        command.Prepare();
        
        command.Parameters.Add(new SqlParameter {ParameterName = "@Id", Value = id });
        command.Parameters.Add(new SqlParameter {ParameterName = "@GroupName", Value = groupName });
        command.Parameters.Add(new SqlParameter {ParameterName = "@UserId", Value = userId });
        command.Parameters.Add(new SqlParameter {ParameterName = "@ImportId", Value = importId });
        
        command.ExecuteNonQuery();

        transaction.Commit();

        return id;
    }

    public void UpdateRecordMapGroupIds()
    {
        //todo giant hack that needs refactoring out.

        var connectionString = _configObj.MSGGenDB01;


        using var connection = new SqlConnection(connectionString);

        var command = connection.CreateCommand();
        command.CommandText = "UPDATE A SET GroupId = B.Id FROM dna.TreeGroups B JOIN dna.TreeRecordMapGroup A on B.GroupName = A.GroupName;";

        connection.Open();

        using var transaction = connection.BeginTransaction();

        command.Transaction = transaction;
        command.Prepare();

        command.ExecuteNonQuery();

        command.CommandText = "UPDATE A set TreeId = B.Id FROM dna.TreeRecord B JOIN dna.TreeRecordMapGroup A on B.[Name] = A.TreeName";

        command.ExecuteNonQuery();

        transaction.Commit();


    }

    public int InsertRecordMapGroup(string groupName, string treeName, int importId, int userId)
    {
        var connectionString = _configObj.MSGGenDB01;

        var nextId = _azureDbHelpers.GetNextId("TreeRecordMapGroup");
        
        using var connection = new SqlConnection(connectionString);

        var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO dna.TreeRecordMapGroup(Id, TreeName, GroupName,ImportId, UserId) VALUES (@Id,@TreeName,@GroupName,@ImportId, @UserId);";

        connection.Open();

        using var transaction = connection.BeginTransaction();

        command.Transaction = transaction;
        command.Prepare();

        command.Parameters.Add(new SqlParameter { ParameterName = "@Id", Value = nextId });
        command.Parameters.Add(new SqlParameter { ParameterName = "@TreeName", Value = treeName });
        command.Parameters.Add(new SqlParameter { ParameterName = "@GroupName", Value = groupName });
        command.Parameters.Add(new SqlParameter { ParameterName = "@UserId", Value = userId });
        command.Parameters.Add(new SqlParameter { ParameterName = "@ImportId", Value = importId });

        command.ExecuteNonQuery();

        transaction.Commit();
        
        return nextId; 
    }

    #endregion

    #region delete commands

    public void DeleteOrigins(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.PersonOrigins WHERE ImportId = " + importId);
    }

    public void DeleteDupes(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.DupeEntries WHERE ImportId = " + importId);
    }

    public void DeleteDupes()
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.DupeEntries");
    }

    public void DeletePersons(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.FTMPersonView WHERE ImportId = " + importId);
    }

    public void DeleteTreeRecord(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.TreeRecord WHERE ImportId = " + importId);
    }

    public void DeleteMarriages(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.Relationships WHERE ImportId = " + importId);
    }

    public void DeleteImports(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.TreeImport WHERE Id = " + importId);
    }

    public void DeleteTreeGroups(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.TreeGroups WHERE ImportId = " + importId);
    }

    public void DeleteRecordMapGroups(int importId)
    {
        _azureDbHelpers.RunCommand("DELETE FROM DNA.TreeRecordMapGroup WHERE ImportId = " + importId);
    }

    #endregion


    #region config

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSqlServer(_configObj.MSGGenDB01);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<IgnoreList>(entity =>
        {
            entity.ToTable("IgnoreList", "DNA");

            entity.Property(e => e.Id).ValueGeneratedNever();

            entity.Property(e => e.Person1).HasMaxLength(500);

            entity.Property(e => e.Person1).HasMaxLength(500);
            
        });

        modelBuilder.Entity<PersonOrigins>(entity =>
        {
            entity.ToTable("PersonOrigins", "DNA");

            entity.Property(e => e.Id).ValueGeneratedNever();

            entity.Property(e => e.Origin).HasMaxLength(500);
        });

        modelBuilder.Entity<DupeEntry>(entity =>
        {
            entity.ToTable("DupeEntries", "DNA");

            entity.Property(e => e.Id).ValueGeneratedNever();

            entity.Property(e => e.Ident).HasMaxLength(1000);

            entity.Property(e => e.Origin).HasMaxLength(500);

            entity.Property(e => e.FirstName).HasMaxLength(500);

            entity.Property(e => e.Surname).HasMaxLength(500);

        });

        modelBuilder.Entity<FTMPersonView>(entity =>
        {
            entity.ToTable("FTMPersonView", "DNA");

            entity.Property(e => e.Id).ValueGeneratedNever();

            entity.Property(e => e.FirstName).HasMaxLength(500);

            entity.Property(e => e.Surname).HasMaxLength(500);

            entity.Property(e => e.Origin).HasMaxLength(250);

            entity.Property(e => e.Lat).HasColumnType("decimal(14, 10)");
            
            entity.Property(e => e.Lng).HasColumnType("decimal(14, 10)");

            entity.Property(e => e.AltLat).HasColumnType("decimal(14, 10)");

            entity.Property(e => e.AltLong).HasColumnType("decimal(14, 10)");
            

        });

        modelBuilder.Entity<Relationships>(entity =>
        {
            entity.ToTable("Relationships", "DNA");

            entity.Property(e => e.Id).ValueGeneratedNever();


        });

        modelBuilder.Entity<TreeRecord>(entity =>
        {
            entity.ToTable("TreeRecord", "DNA");
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name);
            entity.Property(e => e.Origin).HasMaxLength(250);
        });

        modelBuilder.Entity<TreeGroups>(entity =>
        {
            entity.ToTable("TreeGroups", "DNA");
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.GroupName).HasMaxLength(500);
        });
        modelBuilder.Entity<TreeImport>(entity =>
        {
            entity.ToTable("TreeImport", "DNA");
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.FileName).HasMaxLength(100);
        });
        modelBuilder.Entity<TreeRecordMapGroup>(entity =>
        {
            entity.ToTable("TreeRecordMapGroup", "DNA");
            entity.Property(e => e.Id).ValueGeneratedNever();
        });

    

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);


    #endregion
}
