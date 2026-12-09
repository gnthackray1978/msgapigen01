SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- Research groups span imports; the legacy TreeGroups tables remain import/file groups.
IF OBJECT_ID(N'DNA.ResearchGroup',N'U') IS NULL
BEGIN
    CREATE TABLE DNA.ResearchGroup (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ResearchGroup PRIMARY KEY,
        UserId int NOT NULL,
        Name nvarchar(150) NOT NULL,
        Color varchar(7) NOT NULL,
        CONSTRAINT UQ_ResearchGroup_UserName UNIQUE(UserId,Name)
    );
END;
IF OBJECT_ID(N'DNA.TreeResearchGroup',N'U') IS NULL
BEGIN
    CREATE TABLE DNA.TreeResearchGroup (
        TreeId int NOT NULL,
        GroupId int NOT NULL,
        CONSTRAINT PK_TreeResearchGroup PRIMARY KEY(TreeId,GroupId),
        CONSTRAINT FK_TreeResearchGroup_Tree FOREIGN KEY(TreeId) REFERENCES DNA.TreeRecord(Id) ON DELETE CASCADE,
        CONSTRAINT FK_TreeResearchGroup_Group FOREIGN KEY(GroupId) REFERENCES DNA.ResearchGroup(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_TreeResearchGroup_Group ON DNA.TreeResearchGroup(GroupId,TreeId);
END;
IF OBJECT_ID(N'DNA.TreeDnaSegment',N'U') IS NULL
BEGIN
    CREATE TABLE DNA.TreeDnaSegment (
        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TreeDnaSegment PRIMARY KEY,
        TreeId int NOT NULL,
        UserId int NOT NULL,
        Chromosome int NOT NULL,
        StartBp int NOT NULL,
        EndBp int NOT NULL,
        Centimorgans decimal(9,3) NOT NULL,
        GenomeBuild varchar(6) NOT NULL,
        Side varchar(10) NOT NULL,
        Source nvarchar(200) NOT NULL,
        Notes nvarchar(1000) NOT NULL,
        CONSTRAINT FK_TreeDnaSegment_Tree FOREIGN KEY(TreeId) REFERENCES DNA.TreeRecord(Id) ON DELETE CASCADE,
        CONSTRAINT CK_TreeDnaSegment_Chromosome CHECK(Chromosome BETWEEN 1 AND 23),
        CONSTRAINT CK_TreeDnaSegment_Positions CHECK(StartBp>=0 AND EndBp>StartBp),
        CONSTRAINT CK_TreeDnaSegment_Cm CHECK(Centimorgans>0),
        CONSTRAINT CK_TreeDnaSegment_Build CHECK(GenomeBuild IN ('GRCh37','GRCh38')),
        CONSTRAINT CK_TreeDnaSegment_Side CHECK(Side IN ('Unassigned','Maternal','Paternal')),
        CONSTRAINT UQ_TreeDnaSegment_Position UNIQUE(TreeId,Chromosome,StartBp,EndBp,GenomeBuild,Side)
    );
    CREATE INDEX IX_TreeDnaSegment_Owner ON DNA.TreeDnaSegment(UserId,TreeId);
END;

COMMIT TRANSACTION;
