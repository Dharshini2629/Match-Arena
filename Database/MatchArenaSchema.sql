-- Run this script in the MatchArenaDB database using SQL Server Management Studio.

IF OBJECT_ID(N'dbo.Player', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Player
    (
        PlayerID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Player PRIMARY KEY,
        Username nvarchar(50) NOT NULL,
        Region nvarchar(20) NOT NULL,
        SkillRating int NOT NULL CONSTRAINT DF_Player_SkillRating DEFAULT (1000),
        Status nvarchar(20) NOT NULL CONSTRAINT DF_Player_Status DEFAULT (N'Offline'),
        CONSTRAINT CK_Player_SkillRating CHECK (SkillRating >= 0)
    );
END;
GO

IF OBJECT_ID(N'dbo.MatchmakingQueue', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchmakingQueue
    (
        QueueEntryID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_MatchmakingQueue PRIMARY KEY,
        PlayerID int NOT NULL,
        Region nvarchar(20) NOT NULL,
        SkillRating int NOT NULL,
        JoinedAt datetime2 NOT NULL,
        Status nvarchar(20) NOT NULL,
        CONSTRAINT FK_MatchmakingQueue_Player FOREIGN KEY (PlayerID)
            REFERENCES dbo.Player(PlayerID),
        CONSTRAINT CK_MatchmakingQueue_SkillRating CHECK (SkillRating >= 0)
    );
    CREATE INDEX IX_MatchmakingQueue_Region_Status_JoinedAt
        ON dbo.MatchmakingQueue(Region, Status, JoinedAt);
END;
GO

IF OBJECT_ID(N'dbo.Matche', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Matche
    (
        MatchID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Matche PRIMARY KEY,
        Region nvarchar(20) NOT NULL,
        FormedAt datetime2 NOT NULL,
        Status nvarchar(20) NOT NULL
    );
END;
GO

IF OBJECT_ID(N'dbo.MatchParticipant', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchParticipant
    (
        ParticipantID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MatchParticipant PRIMARY KEY,
        MatchID int NOT NULL,
        PlayerID int NOT NULL,
        Team nvarchar(20) NOT NULL,
        CONSTRAINT FK_MatchParticipant_Matche FOREIGN KEY (MatchID)
            REFERENCES dbo.Matche(MatchID),
        CONSTRAINT FK_MatchParticipant_Player FOREIGN KEY (PlayerID)
            REFERENCES dbo.Player(PlayerID),
        CONSTRAINT UQ_MatchParticipant_Match_Player UNIQUE (MatchID, PlayerID)
    );
END;
GO

IF OBJECT_ID(N'dbo.MatchResult', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchResult
    (
        ResultID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_MatchResult PRIMARY KEY,
        MatchID int NOT NULL,
        WinningTeam nvarchar(20) NOT NULL,
        RecordedAt datetime2 NOT NULL,
        CONSTRAINT FK_MatchResult_Matche FOREIGN KEY (MatchID)
            REFERENCES dbo.Matche(MatchID),
        CONSTRAINT UQ_MatchResult_Match UNIQUE (MatchID)
    );
END;
GO

IF OBJECT_ID(N'dbo.LeaderboardEntry', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LeaderboardEntry
    (
        EntryID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LeaderboardEntry PRIMARY KEY,
        PlayerID int NOT NULL,
        SkillRating int NOT NULL,
        UpdatedAt datetime2 NOT NULL,
        CONSTRAINT FK_LeaderboardEntry_Player FOREIGN KEY (PlayerID)
            REFERENCES dbo.Player(PlayerID),
        CONSTRAINT CK_LeaderboardEntry_SkillRating CHECK (SkillRating >= 0)
    );
END;
GO

IF OBJECT_ID(N'dbo.RatingHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.RatingHistory
    (
        RatingHistoryID bigint IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_RatingHistory PRIMARY KEY,
        PlayerID int NOT NULL,
        MatchID int NOT NULL,
        OldSkillRating int NOT NULL,
        NewSkillRating int NOT NULL,
        UpdatedAt datetime2 NOT NULL,
        CONSTRAINT FK_RatingHistory_Player FOREIGN KEY (PlayerID)
            REFERENCES dbo.Player(PlayerID),
        CONSTRAINT FK_RatingHistory_Matche FOREIGN KEY (MatchID)
            REFERENCES dbo.Matche(MatchID),
        CONSTRAINT UQ_RatingHistory_Player_Match UNIQUE (PlayerID, MatchID),
        CONSTRAINT CK_RatingHistory_Ratings CHECK
            (OldSkillRating >= 0 AND NewSkillRating >= 0)
    );
    CREATE INDEX IX_RatingHistory_Player_UpdatedAt
        ON dbo.RatingHistory(PlayerID, UpdatedAt DESC);
END;
GO

IF OBJECT_ID(N'dbo.PlayerBan', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlayerBan
    (
        BanID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PlayerBan PRIMARY KEY,
        PlayerID int NOT NULL,
        Reason nvarchar(500) NOT NULL,
        BannedAt datetime2 NOT NULL,
        ExpiresAt datetime2 NOT NULL,
        IsActive bit NOT NULL,
        CONSTRAINT FK_PlayerBan_Player FOREIGN KEY (PlayerID)
            REFERENCES dbo.Player(PlayerID)
    );
    CREATE INDEX IX_PlayerBan_Active_Player_Expires
        ON dbo.PlayerBan(IsActive, PlayerID, ExpiresAt);
END;
GO

IF OBJECT_ID(N'dbo.MatchEvent', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchEvent
    (
        EventID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_MatchEvent PRIMARY KEY,
        EventKey uniqueidentifier NOT NULL
            CONSTRAINT DF_MatchEvent_EventKey DEFAULT (NEWID()),
        EventType nvarchar(50) NOT NULL,
        PlayerID int NULL,
        MatchID int NULL,
        EventData nvarchar(1000) NULL,
        RecordedAt datetime2 NOT NULL CONSTRAINT DF_MatchEvent_RecordedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT UQ_MatchEvent_EventKey UNIQUE (EventKey)
    );
END;
GO

IF COL_LENGTH(N'dbo.MatchEvent', N'EventKey') IS NULL
BEGIN
    ALTER TABLE dbo.MatchEvent
        ADD EventKey uniqueidentifier NOT NULL
            CONSTRAINT DF_MatchEvent_EventKey DEFAULT (NEWID()) WITH VALUES;
END;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.MatchEvent')
      AND name = N'UQ_MatchEvent_EventKey'
)
BEGIN
    CREATE UNIQUE INDEX UQ_MatchEvent_EventKey
        ON dbo.MatchEvent(EventKey);
END;
GO

IF OBJECT_ID(N'dbo.MatchAlert', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MatchAlert
    (
        AlertID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_MatchAlert PRIMARY KEY,
        MatchID int NOT NULL,
        AlertType nvarchar(50) NOT NULL,
        Message nvarchar(500) NOT NULL,
        CreatedAt datetime2 NOT NULL CONSTRAINT DF_MatchAlert_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MatchAlert_Matche FOREIGN KEY (MatchID)
            REFERENCES dbo.Matche(MatchID)
    );
END;
GO
