SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'DNA.FTMPersonView', N'SubTreeName') IS NULL
    ALTER TABLE [DNA].[FTMPersonView] ADD [SubTreeName] nvarchar(100) NULL;

IF COL_LENGTH(N'DNA.FTMPersonView', N'Lineage') IS NULL
    ALTER TABLE [DNA].[FTMPersonView] ADD [Lineage] nvarchar(100) NULL;

IF COL_LENGTH(N'DNA.FTMPersonView', N'SegInfo') IS NULL
    ALTER TABLE [DNA].[FTMPersonView] ADD [SegInfo] nvarchar(100) NULL;

IF COL_LENGTH(N'DNA.FTMPersonView', N'Source') IS NULL
    ALTER TABLE [DNA].[FTMPersonView] ADD [Source] nvarchar(100) NULL;

IF COL_LENGTH(N'DNA.FTMPersonView', N'SubGroup') IS NULL
    ALTER TABLE [DNA].[FTMPersonView] ADD [SubGroup] nvarchar(100) NULL;

COMMIT TRANSACTION;
