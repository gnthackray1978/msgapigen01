SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- Keep research notes on the stable tree record, independently of imported people.
IF COL_LENGTH(N'DNA.TreeRecord',N'Notes') IS NULL
BEGIN
    ALTER TABLE DNA.TreeRecord ADD Notes nvarchar(max) NOT NULL
        CONSTRAINT DF_TreeRecord_Notes DEFAULT(N'') WITH VALUES;
END;

COMMIT TRANSACTION;
