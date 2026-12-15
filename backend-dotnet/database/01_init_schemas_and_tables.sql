-- =============================================================================
-- SCRIPT KHỞI TẠO CƠ SỞ DỮ LIỆU AN TOÀN (IDEMPOTENT) CHO MODULAR MONOLITH
-- Dự án: HIGEN-ABSA (Hierarchical Insight Generation for E-commerce Natural Language)
-- Hệ quản trị CSDL: Microsoft SQL Server
-- Lưu ý: Script không sử dụng DROP TABLE; an toàn khi chạy lặp lại (không mất dữ liệu).
--        Khuyến nghị dùng EF Core Migrations theo từng schema khi nâng cấp cấu trúc bảng.
-- =============================================================================

IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'HigenAbsaDb')
BEGIN
    CREATE DATABASE [HigenAbsaDb];
END
GO

USE [HigenAbsaDb];
GO

-- 1. TẠO CÁC SCHEMA NẾU CHƯA CÓ
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'security')   EXEC('CREATE SCHEMA security');
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'coresync')   EXEC('CREATE SCHEMA coresync');
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'inference')  EXEC('CREATE SCHEMA inference');
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'engagement') EXEC('CREATE SCHEMA engagement');
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'reporting')  EXEC('CREATE SCHEMA reporting');
GO

-- =============================================================================
-- 1. SCHEMA: security
-- =============================================================================

IF OBJECT_ID('security.Tenants', 'U') IS NULL
BEGIN
    CREATE TABLE security.Tenants (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        Name NVARCHAR(200) NOT NULL,
        PlanTier NVARCHAR(50) NOT NULL DEFAULT 'PRO',
        IsActive BIT NOT NULL DEFAULT 1,
        QuotaPerMonth INT NOT NULL DEFAULT 10000,
        UsedQuotaThisMonth INT NOT NULL DEFAULT 0,
        QuotaPeriodStart DATETIMEOFFSET NOT NULL DEFAULT '2026-01-01T00:00:00+00:00',
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM security.Tenants WHERE Id = '00000000-0000-0000-0000-000000000001')
BEGIN
    INSERT INTO security.Tenants (Id, Name, PlanTier, IsActive, QuotaPerMonth, UsedQuotaThisMonth, QuotaPeriodStart, CreatedAt)
    VALUES ('00000000-0000-0000-0000-000000000001', N'HIGEN Default Tenant', 'ENTERPRISE', 1, 100000, 0, '2026-01-01T00:00:00+00:00', SYSDATETIMEOFFSET());
END
GO

IF OBJECT_ID('security.SystemUsers', 'U') IS NULL
BEGIN
    CREATE TABLE security.SystemUsers (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        Email NVARCHAR(256) NOT NULL UNIQUE,
        PasswordHash NVARCHAR(MAX) NOT NULL,
        FullName NVARCHAR(200) NOT NULL,
        PhoneNumber NVARCHAR(20) NULL,
        Role NVARCHAR(50) NOT NULL DEFAULT 'STORE_MANAGER',
        IsActive BIT NOT NULL DEFAULT 1,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
END
GO

IF OBJECT_ID('security.RefreshTokens', 'U') IS NULL
BEGIN
    CREATE TABLE security.RefreshTokens (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        UserId UNIQUEIDENTIFIER NOT NULL,
        Token NVARCHAR(500) NOT NULL UNIQUE,
        ExpiresAt DATETIMEOFFSET NOT NULL,
        CreatedByIp NVARCHAR(45) NULL,
        IsRevoked BIT NOT NULL DEFAULT 0,
        RevokedAt DATETIMEOFFSET NULL,
        RevokedByIp NVARCHAR(45) NULL,
        ReplacedByToken NVARCHAR(500) NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL,
        CONSTRAINT FK_RefreshTokens_SystemUsers FOREIGN KEY (UserId) REFERENCES security.SystemUsers(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_RefreshTokens_UserId_IsRevoked ON security.RefreshTokens(UserId, IsRevoked);
END
GO

-- =============================================================================
-- 2. SCHEMA: coresync
-- =============================================================================

IF OBJECT_ID('coresync.Platforms', 'U') IS NULL
BEGIN
    CREATE TABLE coresync.Platforms (
        Id INT PRIMARY KEY,
        Code NVARCHAR(50) NOT NULL UNIQUE,
        Name NVARCHAR(100) NOT NULL,
        ApiBaseUrl NVARCHAR(255) NULL,
        IsActive BIT NOT NULL DEFAULT 1,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
    );
END
GO

IF OBJECT_ID('coresync.StoreConnections', 'U') IS NULL
BEGIN
    CREATE TABLE coresync.StoreConnections (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        PlatformId INT NOT NULL,
        StoreName NVARCHAR(200) NOT NULL,
        StoreCodeOnPlatform NVARCHAR(100) NOT NULL,
        AccessToken NVARCHAR(MAX) NULL,
        RefreshToken NVARCHAR(MAX) NULL,
        TokenExpiresAt DATETIMEOFFSET NULL,
        Status NVARCHAR(30) NOT NULL DEFAULT 'CONNECTED',
        LastSyncedAt DATETIMEOFFSET NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL,
        CONSTRAINT FK_StoreConnections_Platforms FOREIGN KEY (PlatformId) REFERENCES coresync.Platforms(Id)
    );
END
GO

IF OBJECT_ID('coresync.Products', 'U') IS NULL
BEGIN
    CREATE TABLE coresync.Products (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        StoreId UNIQUEIDENTIFIER NOT NULL,
        PlatformProductId NVARCHAR(100) NOT NULL,
        Sku NVARCHAR(100) NULL,
        Name NVARCHAR(500) NOT NULL,
        ImageUrl NVARCHAR(MAX) NULL,
        ProductUrl NVARCHAR(MAX) NULL,
        CategoryName NVARCHAR(200) NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL,
        CONSTRAINT FK_Products_StoreConnections FOREIGN KEY (StoreId) REFERENCES coresync.StoreConnections(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID('coresync.Customers', 'U') IS NULL
BEGIN
    CREATE TABLE coresync.Customers (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        StoreId UNIQUEIDENTIFIER NOT NULL,
        PlatformUserId NVARCHAR(100) NOT NULL,
        DisplayName NVARCHAR(200) NULL,
        AvatarUrl NVARCHAR(MAX) NULL,
        TotalReviewsCount INT NOT NULL DEFAULT 1,
        RiskLevel NVARCHAR(30) NOT NULL DEFAULT 'NORMAL',
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL,
        CONSTRAINT FK_Customers_StoreConnections FOREIGN KEY (StoreId) REFERENCES coresync.StoreConnections(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID('coresync.Reviews', 'U') IS NULL
BEGIN
    CREATE TABLE coresync.Reviews (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        StoreId UNIQUEIDENTIFIER NULL,
        ProductId UNIQUEIDENTIFIER NULL,
        CustomerId UNIQUEIDENTIFIER NULL,
        PlatformReviewId NVARCHAR(100) NOT NULL UNIQUE,
        OrderIdOnPlatform NVARCHAR(100) NULL,
        Rating TINYINT NOT NULL DEFAULT 5,
        CommentText NVARCHAR(MAX) NULL,
        MediaUrlsJson NVARCHAR(MAX) NULL,
        ReviewCreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        SyncedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        Status NVARCHAR(30) NOT NULL DEFAULT 'PENDING',
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL,
        CONSTRAINT FK_Reviews_StoreConnections FOREIGN KEY (StoreId) REFERENCES coresync.StoreConnections(Id) ON DELETE CASCADE,
        CONSTRAINT FK_Reviews_Products FOREIGN KEY (ProductId) REFERENCES coresync.Products(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_Reviews_Customers FOREIGN KEY (CustomerId) REFERENCES coresync.Customers(Id) ON DELETE NO ACTION
    );
    CREATE INDEX IX_Reviews_Store_Status_Rating ON coresync.Reviews(StoreId, Status, Rating);
    CREATE INDEX IX_Reviews_ReviewCreatedAt ON coresync.Reviews(ReviewCreatedAt);
END
GO

-- =============================================================================
-- 3. SCHEMA: inference
-- =============================================================================

IF OBJECT_ID('inference.ReviewAIAnalysis', 'U') IS NULL
BEGIN
    CREATE TABLE inference.ReviewAIAnalysis (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        ReviewId UNIQUEIDENTIFIER NOT NULL UNIQUE,
        OverallSentiment NVARCHAR(30) NOT NULL DEFAULT 'POS',
        SentimentScore REAL NOT NULL DEFAULT 0.0,
        IsSpam BIT NOT NULL DEFAULT 0,
        IsIntentQa BIT NOT NULL DEFAULT 0,
        CustomerInsight NVARCHAR(MAX) NULL,
        RootCause NVARCHAR(MAX) NULL,
        BusinessRecommendation NVARCHAR(MAX) NULL,
        SuggestedSellerResponse NVARCHAR(MAX) NULL,
        Language NVARCHAR(10) NOT NULL DEFAULT 'vi',
        ModelVersion NVARCHAR(50) NOT NULL DEFAULT 'ViSoBERT-ABSA-v8',
        ProcessedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_ReviewAIAnalysis_OverallSentiment ON inference.ReviewAIAnalysis(OverallSentiment);
END
GO

IF OBJECT_ID('inference.ReviewAspects', 'U') IS NULL
BEGIN
    CREATE TABLE inference.ReviewAspects (
        Id BIGINT IDENTITY(1,1) PRIMARY KEY,
        ReviewId UNIQUEIDENTIFIER NOT NULL,
        MacroCategory NVARCHAR(50) NOT NULL,
        MicroAspect NVARCHAR(100) NOT NULL,
        Sentiment NVARCHAR(30) NOT NULL DEFAULT 'POS',
        AspectScore REAL NOT NULL DEFAULT 1.0,
        AspectThreshold REAL NULL,
        SentimentScore REAL NOT NULL DEFAULT 1.0,
        SentimentThreshold REAL NULL,
        EvidenceText NVARCHAR(500) NULL,
        EvidenceStart INT NULL,
        EvidenceEnd INT NULL,
        EvidenceSource NVARCHAR(50) NULL,
        OverrideReason NVARCHAR(255) NULL
    );
    CREATE INDEX IX_ReviewAspects_ReviewId ON inference.ReviewAspects(ReviewId);
    CREATE INDEX IX_ReviewAspects_MacroCategory ON inference.ReviewAspects(MacroCategory);
END
GO

IF OBJECT_ID('inference.ReviewKeywords', 'U') IS NULL
BEGIN
    CREATE TABLE inference.ReviewKeywords (
        Id BIGINT IDENTITY(1,1) PRIMARY KEY,
        ReviewId UNIQUEIDENTIFIER NOT NULL,
        Keyword NVARCHAR(100) NOT NULL,
        Weight REAL NOT NULL DEFAULT 1.0
    );
    CREATE INDEX IX_ReviewKeywords_ReviewId ON inference.ReviewKeywords(ReviewId);
    CREATE INDEX IX_ReviewKeywords_Keyword ON inference.ReviewKeywords(Keyword);
END
GO

IF OBJECT_ID('inference.ReviewKeywords', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ReviewKeywords_Keyword' AND object_id = OBJECT_ID('inference.ReviewKeywords'))
BEGIN
    CREATE INDEX IX_ReviewKeywords_Keyword ON inference.ReviewKeywords(Keyword);
END
GO

IF OBJECT_ID('inference.LabelFeedbacks', 'U') IS NULL
BEGIN
    CREATE TABLE inference.LabelFeedbacks (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        ReviewId UNIQUEIDENTIFIER NULL,
        ReviewText NVARCHAR(MAX) NOT NULL,
        PredictedOverall NVARCHAR(30) NULL,
        CorrectedOverall NVARCHAR(30) NOT NULL DEFAULT 'NEU',
        CorrectedAspectsJson NVARCHAR(MAX) NOT NULL DEFAULT '[]',
        Notes NVARCHAR(500) NULL,
        SubmittedByUserId UNIQUEIDENTIFIER NULL,
        ExportedForTraining BIT NOT NULL DEFAULT 0,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_LabelFeedbacks_CorrectedOverall ON inference.LabelFeedbacks(CorrectedOverall);
    CREATE INDEX IX_LabelFeedbacks_ExportedForTraining ON inference.LabelFeedbacks(ExportedForTraining);
END
GO

-- =============================================================================
-- 4. SCHEMA: engagement
-- =============================================================================

IF OBJECT_ID('engagement.ResponseTemplates', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.ResponseTemplates (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        StoreId UNIQUEIDENTIFIER NULL,
        Title NVARCHAR(200) NOT NULL,
        TargetRating TINYINT NULL,
        TargetSentiment NVARCHAR(50) NULL,
        TargetAspect NVARCHAR(100) NULL,
        ContentTemplate NVARCHAR(MAX) NOT NULL,
        IsActive BIT NOT NULL DEFAULT 1,
        CreatedByUserId UNIQUEIDENTIFIER NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
END
GO

IF OBJECT_ID('engagement.AutomationRules', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.AutomationRules (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        StoreId UNIQUEIDENTIFIER NULL,
        RuleName NVARCHAR(200) NOT NULL,
        MinRating TINYINT NOT NULL DEFAULT 1,
        MaxRating TINYINT NOT NULL DEFAULT 5,
        ApplySentimentsJson NVARCHAR(MAX) NULL,
        ActionType NVARCHAR(50) NOT NULL DEFAULT 'AUTO_REPLY_IMMEDIATELY',
        DelayMinutes INT NOT NULL DEFAULT 0,
        SelectedTemplateId UNIQUEIDENTIFIER NULL,
        UseAiGenerative BIT NOT NULL DEFAULT 0,
        AutoCreateTicket BIT NOT NULL DEFAULT 0,
        IsEnabled BIT NOT NULL DEFAULT 1,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
END
GO

IF OBJECT_ID('engagement.ReviewResponses', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.ReviewResponses (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        ReviewId UNIQUEIDENTIFIER NOT NULL,
        ResponseText NVARCHAR(MAX) NOT NULL,
        ResponseType NVARCHAR(50) NOT NULL DEFAULT 'AUTOMATIC',
        TemplateId UNIQUEIDENTIFIER NULL,
        AiGeneratedSuggestion NVARCHAR(MAX) NULL,
        RespondedByUserId UNIQUEIDENTIFIER NULL,
        PlatformResponseId NVARCHAR(100) NULL,
        Status NVARCHAR(50) NOT NULL DEFAULT 'SENT',
        ErrorMessage NVARCHAR(MAX) NULL,
        SentAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_ReviewResponses_ReviewId ON engagement.ReviewResponses(ReviewId);
END
GO

IF OBJECT_ID('engagement.Tickets', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.Tickets (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        ReviewId UNIQUEIDENTIFIER NOT NULL,
        StoreId UNIQUEIDENTIFIER NOT NULL,
        CustomerId UNIQUEIDENTIFIER NULL,
        CustomerName NVARCHAR(150) NULL,
        CustomerPhone NVARCHAR(50) NULL,
        Title NVARCHAR(255) NOT NULL,
        Description NVARCHAR(MAX) NULL,
        Priority NVARCHAR(50) NOT NULL DEFAULT 'MEDIUM',
        Status NVARCHAR(50) NOT NULL DEFAULT 'OPEN',
        AssignedToUserId UNIQUEIDENTIFIER NULL,
        ResolutionNote NVARCHAR(MAX) NULL,
        ResolvedAt DATETIMEOFFSET NULL,
        DueAt DATETIMEOFFSET NULL,
        IsSlaBreached BIT NOT NULL DEFAULT 0,
        EscalatedAt DATETIMEOFFSET NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_Tickets_AssignedToUserId_Status ON engagement.Tickets(AssignedToUserId, Status);
    CREATE INDEX IX_Tickets_ReviewId ON engagement.Tickets(ReviewId);
    CREATE INDEX IX_Tickets_Status_IsSlaBreached_DueAt ON engagement.Tickets(Status, IsSlaBreached, DueAt);
END
GO

IF COL_LENGTH('engagement.Tickets', 'DueAt') IS NULL
    ALTER TABLE engagement.Tickets ADD DueAt DATETIMEOFFSET NULL;
IF COL_LENGTH('engagement.Tickets', 'IsSlaBreached') IS NULL
    ALTER TABLE engagement.Tickets ADD IsSlaBreached BIT NOT NULL DEFAULT 0;
IF COL_LENGTH('engagement.Tickets', 'EscalatedAt') IS NULL
    ALTER TABLE engagement.Tickets ADD EscalatedAt DATETIMEOFFSET NULL;
GO

IF OBJECT_ID('engagement.Notifications', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.Notifications (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        UserId UNIQUEIDENTIFIER NULL,
        StoreId UNIQUEIDENTIFIER NULL,
        Type NVARCHAR(50) NOT NULL DEFAULT 'NEGATIVE_REVIEW',
        Severity NVARCHAR(20) NOT NULL DEFAULT 'INFO',
        Title NVARCHAR(255) NOT NULL,
        Message NVARCHAR(MAX) NOT NULL,
        ReferenceId UNIQUEIDENTIFIER NULL,
        ReferenceType NVARCHAR(50) NULL,
        IsRead BIT NOT NULL DEFAULT 0,
        ReadAt DATETIMEOFFSET NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_Notifications_UserId_IsRead_CreatedAt ON engagement.Notifications(UserId, IsRead, CreatedAt);
    CREATE INDEX IX_Notifications_StoreId_Type_CreatedAt ON engagement.Notifications(StoreId, Type, CreatedAt);
END
GO

-- =============================================================================
-- 5. SCHEMA: reporting
-- =============================================================================

IF OBJECT_ID('reporting.AuditLogs', 'U') IS NULL
BEGIN
    CREATE TABLE reporting.AuditLogs (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        UserId UNIQUEIDENTIFIER NULL,
        Action NVARCHAR(100) NOT NULL,
        EntityName NVARCHAR(100) NOT NULL,
        EntityId NVARCHAR(100) NULL,
        Details NVARCHAR(MAX) NULL,
        OldValuesJson NVARCHAR(MAX) NULL,
        NewValuesJson NVARCHAR(MAX) NULL,
        IpAddress NVARCHAR(50) NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_AuditLogs_UserId ON reporting.AuditLogs(UserId);
    CREATE INDEX IX_AuditLogs_CreatedAt ON reporting.AuditLogs(CreatedAt);
END
GO

IF OBJECT_ID('reporting.DailyPlatformSummaries', 'U') IS NULL
BEGIN
    CREATE TABLE reporting.DailyPlatformSummaries (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        SummaryDate DATE NOT NULL,
        PlatformCode NVARCHAR(50) NOT NULL,
        TotalReviews INT NOT NULL DEFAULT 0,
        PositiveCount INT NOT NULL DEFAULT 0,
        NegativeCount INT NOT NULL DEFAULT 0,
        NeutralCount INT NOT NULL DEFAULT 0,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE UNIQUE INDEX IX_DailyPlatformSummaries_Date_Platform ON reporting.DailyPlatformSummaries(SummaryDate, PlatformCode);
END
GO

-- =============================================================================
-- SEED INITIAL DATA (IDEMPOTENT - CHỈ THÊM KHI CHƯA TỒN TẠI)
-- =============================================================================

-- 1. Users (Mật khẩu mặc định: Password123!)
IF NOT EXISTS (SELECT 1 FROM security.SystemUsers WHERE Email = 'admin@higen.vn')
BEGIN
    INSERT INTO security.SystemUsers (Id, Email, PasswordHash, FullName, PhoneNumber, Role, IsActive, CreatedAt)
    VALUES ('11111111-1111-1111-1111-111111111111', 'admin@higen.vn', '$2a$11$p7qoCzngODNWT763hFCg8eNwwkgzJRjVdDRwsCx3BtAjixR5sJFTu', N'System Administrator', '0901234567', 'ADMIN', 1, SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM security.SystemUsers WHERE Email = 'admin@higen-absa.com')
BEGIN
    INSERT INTO security.SystemUsers (Id, Email, PasswordHash, FullName, PhoneNumber, Role, IsActive, CreatedAt)
    VALUES ('11111111-1111-1111-1111-111111111112', 'admin@higen-absa.com', '$2a$11$p7qoCzngODNWT763hFCg8eNwwkgzJRjVdDRwsCx3BtAjixR5sJFTu', N'HIGEN Administrator', '0987654321', 'ADMIN', 1, SYSDATETIMEOFFSET());
END

-- 2. Platforms
IF NOT EXISTS (SELECT 1 FROM coresync.Platforms WHERE Id = 1)
    INSERT INTO coresync.Platforms (Id, Code, Name, ApiBaseUrl, IsActive, CreatedAt) VALUES (1, 'SHOPEE', N'Shopee Việt Nam', 'https://api.shopee.vn', 1, SYSDATETIMEOFFSET());
IF NOT EXISTS (SELECT 1 FROM coresync.Platforms WHERE Id = 2)
    INSERT INTO coresync.Platforms (Id, Code, Name, ApiBaseUrl, IsActive, CreatedAt) VALUES (2, 'LAZADA', N'Lazada Việt Nam', 'https://api.lazada.vn', 1, SYSDATETIMEOFFSET());
IF NOT EXISTS (SELECT 1 FROM coresync.Platforms WHERE Id = 3)
    INSERT INTO coresync.Platforms (Id, Code, Name, ApiBaseUrl, IsActive, CreatedAt) VALUES (3, 'TIKI', N'Tiki Việt Nam', 'https://api.tiki.vn', 1, SYSDATETIMEOFFSET());
IF NOT EXISTS (SELECT 1 FROM coresync.Platforms WHERE Id = 4)
    INSERT INTO coresync.Platforms (Id, Code, Name, ApiBaseUrl, IsActive, CreatedAt) VALUES (4, 'TIKTOK_SHOP', N'TikTok Shop Việt Nam', 'https://api.tiktok.com', 1, SYSDATETIMEOFFSET());

-- 3. Sample Store / Product / Customer / Review / Analysis / Template / Rule
IF NOT EXISTS (SELECT 1 FROM coresync.StoreConnections WHERE Id = '22222222-2222-2222-2222-222222222222')
BEGIN
    INSERT INTO coresync.StoreConnections (Id, PlatformId, StoreName, StoreCodeOnPlatform, Status, CreatedAt)
    VALUES ('22222222-2222-2222-2222-222222222222', 1, N'HIGEN Official Store', 'HIGEN_SHOP_01', 'CONNECTED', SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM coresync.Products WHERE Id = '33333333-3333-3333-3333-333333333333')
BEGIN
    INSERT INTO coresync.Products (Id, StoreId, PlatformProductId, Sku, Name, CategoryName, CreatedAt)
    VALUES ('33333333-3333-3333-3333-333333333333', '22222222-2222-2222-2222-222222222222', 'SP_001', 'HIGEN-AIR-01', N'Tai nghe Bluetooth HIGEN AirPro Chống ồn', N'Thiết bị âm thanh', SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM coresync.Customers WHERE Id = '44444444-4444-4444-4444-444444444444')
BEGIN
    INSERT INTO coresync.Customers (Id, StoreId, PlatformUserId, DisplayName, TotalReviewsCount, RiskLevel, CreatedAt)
    VALUES ('44444444-4444-4444-4444-444444444444', '22222222-2222-2222-2222-222222222222', 'USER_SHOPEE_99', N'Nguyễn Văn A', 3, 'NORMAL', SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM coresync.Reviews WHERE Id = '55555555-5555-5555-5555-555555555555')
BEGIN
    INSERT INTO coresync.Reviews (Id, StoreId, ProductId, CustomerId, PlatformReviewId, OrderIdOnPlatform, Rating, CommentText, Status, ReviewCreatedAt, SyncedAt, CreatedAt)
    VALUES ('55555555-5555-5555-5555-555555555555', '22222222-2222-2222-2222-222222222222', '33333333-3333-3333-3333-333333333333', '44444444-4444-4444-4444-444444444444', 'REV_SHOPEE_001', 'ORD_20261031_001', 5, N'Sản phẩm nghe rất hay, bass ấm, giao hàng siêu nhanh, shop phục vụ chu đáo.', 'REPLIED', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM inference.ReviewAIAnalysis WHERE Id = '66666666-6666-6666-6666-666666666666')
BEGIN
    INSERT INTO inference.ReviewAIAnalysis (Id, ReviewId, OverallSentiment, SentimentScore, IsSpam, IsIntentQa, CustomerInsight, SuggestedSellerResponse, Language, ModelVersion, ProcessedAt, CreatedAt)
    VALUES ('66666666-6666-6666-6666-666666666666', '55555555-5555-5555-5555-555555555555', 'POS', 0.96, 0, 0, N'Khách hàng đánh giá rất cao chất âm và tốc độ giao hàng của shop', N'HIGEN chân thành cảm ơn bạn đã tin dùng sản phẩm Tai nghe AirPro!', 'vi', 'ViSoBERT-ABSA-v8', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());

    INSERT INTO inference.ReviewAspects (ReviewId, MacroCategory, MicroAspect, Sentiment, AspectScore, SentimentScore, EvidenceText)
    VALUES
        ('55555555-5555-5555-5555-555555555555', 'PRODUCT', N'CHẤT_ÂM', 'POS', 0.98, 0.95, N'Sản phẩm nghe rất hay, bass ấm'),
        ('55555555-5555-5555-5555-555555555555', 'SHIPPING', N'TỐC_ĐỘ_GIAO_HÀNG', 'POS', 0.99, 0.98, N'giao hàng siêu nhanh'),
        ('55555555-5555-5555-5555-555555555555', 'SERVICE', N'THÁI_ĐỘ_PHỤC_VỤ', 'POS', 0.95, 0.96, N'shop phục vụ chu đáo');
END

IF NOT EXISTS (SELECT 1 FROM engagement.ResponseTemplates WHERE Id = '77777777-7777-7777-7777-777777777777')
BEGIN
    INSERT INTO engagement.ResponseTemplates (Id, StoreId, Title, TargetRating, TargetSentiment, ContentTemplate, IsActive, CreatedAt)
    VALUES ('77777777-7777-7777-7777-777777777777', '22222222-2222-2222-2222-222222222222', N'Mẫu cảm ơn đánh giá 5 sao', 5, 'POS', N'Dạ HIGEN chân thành cảm ơn bạn đã tin tưởng và đánh giá 5 sao cho shop!', 1, SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM engagement.AutomationRules WHERE Id = '88888888-8888-8888-8888-888888888888')
BEGIN
    INSERT INTO engagement.AutomationRules (Id, StoreId, RuleName, MinRating, MaxRating, ActionType, DelayMinutes, IsEnabled, CreatedAt)
    VALUES ('88888888-8888-8888-8888-888888888888', '22222222-2222-2222-2222-222222222222', N'Tự động phản hồi đánh giá tích cực', 5, 5, 'AUTO_REPLY_IMMEDIATELY', 0, 1, SYSDATETIMEOFFSET());
END
GO

-- =============================================================================
-- P3-SAAS-01: BỔ SUNG CỘT TenantId & INDEX CÔ LẬP DỮ LIỆU TRÊN TOÀN BỘ 5 SCHEMA
-- =============================================================================
DECLARE @TenantTables TABLE (SchemaName SYSNAME, TableName SYSNAME);
INSERT INTO @TenantTables VALUES
    ('security', 'SystemUsers'),
    ('security', 'RefreshTokens'),
    ('coresync', 'StoreConnections'),
    ('coresync', 'Products'),
    ('coresync', 'Customers'),
    ('coresync', 'Reviews'),
    ('inference', 'ReviewAIAnalysis'),
    ('inference', 'ReviewAspects'),
    ('inference', 'ReviewKeywords'),
    ('inference', 'LabelFeedbacks'),
    ('engagement', 'ResponseTemplates'),
    ('engagement', 'AutomationRules'),
    ('engagement', 'ReviewResponses'),
    ('engagement', 'Tickets'),
    ('engagement', 'Notifications'),
    ('reporting', 'AuditLogs'),
    ('reporting', 'DailyPlatformSummaries');

DECLARE @sch SYSNAME, @tbl SYSNAME, @sql NVARCHAR(MAX);
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR SELECT SchemaName, TableName FROM @TenantTables;
OPEN cur;
FETCH NEXT FROM cur INTO @sch, @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(@sch + '.' + @tbl, 'U') IS NOT NULL
    BEGIN
        IF COL_LENGTH(@sch + '.' + @tbl, 'TenantId') IS NULL
        BEGIN
            SET @sql = N'ALTER TABLE ' + QUOTENAME(@sch) + N'.' + QUOTENAME(@tbl)
                     + N' ADD TenantId UNIQUEIDENTIFIER NOT NULL CONSTRAINT '
                     + QUOTENAME('DF_' + @sch + '_' + @tbl + '_TenantId')
                     + N' DEFAULT ''00000000-0000-0000-0000-000000000001'';';
            EXEC sp_executesql @sql;
        END

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_' + @tbl + '_TenantId' AND object_id = OBJECT_ID(@sch + '.' + @tbl))
        BEGIN
            SET @sql = N'CREATE INDEX ' + QUOTENAME('IX_' + @tbl + '_TenantId')
                     + N' ON ' + QUOTENAME(@sch) + N'.' + QUOTENAME(@tbl) + N'(TenantId);';
            EXEC sp_executesql @sql;
        END
    END
    FETCH NEXT FROM cur INTO @sch, @tbl;
END
CLOSE cur;
DEALLOCATE cur;
GO

-- =============================================================================
-- P3-SAAS-02: SCHEMA messaging & BẢNG OutboxMessages CHO TRANSACTIONAL OUTBOX
-- =============================================================================
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = N'messaging')
    EXEC('CREATE SCHEMA [messaging]');
GO

IF OBJECT_ID('messaging.OutboxMessages', 'U') IS NULL
BEGIN
    CREATE TABLE messaging.OutboxMessages (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        EventId UNIQUEIDENTIFIER NOT NULL,
        TenantId UNIQUEIDENTIFIER NOT NULL DEFAULT '00000000-0000-0000-0000-000000000001',
        EventType NVARCHAR(500) NOT NULL,
        PayloadJson NVARCHAR(MAX) NOT NULL,
        OccurredOnUtc DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        ProcessedOnUtc DATETIMEOFFSET NULL,
        RetryCount INT NOT NULL DEFAULT 0,
        NextRetryAtUtc DATETIMEOFFSET NULL,
        LastError NVARCHAR(2000) NULL,
        IsDeadLettered BIT NOT NULL DEFAULT 0,
        LockedBy NVARCHAR(128) NULL,
        LockedUntilUtc DATETIMEOFFSET NULL
    );
    CREATE UNIQUE INDEX IX_OutboxMessages_EventId ON messaging.OutboxMessages(EventId);
    CREATE INDEX IX_OutboxMessages_Relay ON messaging.OutboxMessages(IsDeadLettered, ProcessedOnUtc, NextRetryAtUtc);
END
GO

-- =============================================================================
-- WAVE 1 (P0): CẬP NHẬT UNIQUE INDEX ĐA TENANT & SEED SUPER_ADMIN / CSKH_STAFF
-- =============================================================================
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DailyPlatformSummaries_Date_Platform' AND object_id = OBJECT_ID('reporting.DailyPlatformSummaries'))
    DROP INDEX IX_DailyPlatformSummaries_Date_Platform ON reporting.DailyPlatformSummaries;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DailyPlatformSummaries_TenantId_Date_Platform' AND object_id = OBJECT_ID('reporting.DailyPlatformSummaries'))
    CREATE UNIQUE INDEX IX_DailyPlatformSummaries_TenantId_Date_Platform ON reporting.DailyPlatformSummaries(TenantId, SummaryDate, PlatformCode);
GO

DECLARE @uqReviewConstraint SYSNAME;
SELECT @uqReviewConstraint = kc.name
FROM sys.key_constraints kc
JOIN sys.index_columns ic ON kc.parent_object_id = ic.object_id AND kc.unique_index_id = ic.index_id
JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
WHERE kc.parent_object_id = OBJECT_ID('coresync.Reviews')
  AND kc.type = 'UQ'
  AND c.name = 'PlatformReviewId';
IF @uqReviewConstraint IS NOT NULL
BEGIN
    DECLARE @dropReviewUqSql NVARCHAR(MAX) = N'ALTER TABLE coresync.Reviews DROP CONSTRAINT ' + QUOTENAME(@uqReviewConstraint) + N';';
    EXEC(@dropReviewUqSql);
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Reviews_TenantId_PlatformReviewId' AND object_id = OBJECT_ID('coresync.Reviews'))
    CREATE UNIQUE INDEX IX_Reviews_TenantId_PlatformReviewId ON coresync.Reviews(TenantId, PlatformReviewId);
GO

-- Seed tài khoản SUPER_ADMIN & CSKH_STAFF mặc định (Mật khẩu: Password123!)
IF NOT EXISTS (SELECT 1 FROM security.SystemUsers WHERE Email = 'superadmin@higen.vn')
BEGIN
    INSERT INTO security.SystemUsers (Id, TenantId, Email, PasswordHash, FullName, PhoneNumber, Role, IsActive, CreatedAt)
    VALUES ('11111111-1111-1111-1111-111111111113', '00000000-0000-0000-0000-000000000001', 'superadmin@higen.vn', '$2a$11$p7qoCzngODNWT763hFCg8eNwwkgzJRjVdDRwsCx3BtAjixR5sJFTu', N'Platform Super Admin', '0900000001', 'SUPER_ADMIN', 1, SYSDATETIMEOFFSET());
END

IF NOT EXISTS (SELECT 1 FROM security.SystemUsers WHERE Email = 'cskh@higen.vn')
BEGIN
    INSERT INTO security.SystemUsers (Id, TenantId, Email, PasswordHash, FullName, PhoneNumber, Role, IsActive, CreatedAt)
    VALUES ('11111111-1111-1111-1111-111111111114', '00000000-0000-0000-0000-000000000001', 'cskh@higen.vn', '$2a$11$p7qoCzngODNWT763hFCg8eNwwkgzJRjVdDRwsCx3BtAjixR5sJFTu', N'Nhân Viên CSKH', '0900000002', 'CSKH_STAFF', 1, SYSDATETIMEOFFSET());
END
GO

-- =============================================================================
-- WAVE 4 (P2): UNIQUE INDEX CHỐNG TRÙNG TICKET & AUTO-RESPONSE KHI SCALE WORKER
-- =============================================================================
SET QUOTED_IDENTIFIER ON;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Tickets_TenantId_ReviewId' AND object_id = OBJECT_ID('engagement.Tickets'))
    CREATE UNIQUE INDEX IX_Tickets_TenantId_ReviewId ON engagement.Tickets(TenantId, ReviewId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ReviewResponses_TenantId_ReviewId_Auto' AND object_id = OBJECT_ID('engagement.ReviewResponses'))
    CREATE UNIQUE INDEX IX_ReviewResponses_TenantId_ReviewId_Auto ON engagement.ReviewResponses(TenantId, ReviewId) WHERE [ResponseType] = 'AUTOMATIC';
GO

-- =============================================================================
-- P1-BE-02: QUARTZ.NET ADO JOB STORE (SQL SERVER) - LICH BEN VUNG QUA RESTART (IDEMPOTENT)
-- Bang chuan Quartz.NET 4.x (schema dbo, prefix QRTZ_) - sinh tu tables_sqlServer.sql chinh thuc
-- =============================================================================
IF OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_EXECUTION_HISTORY] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [ENTRY_ID] nvarchar(140) NOT NULL,
  [INSTANCE_NAME] nvarchar(200) NOT NULL,
  [JOB_NAME] nvarchar(150) NOT NULL,
  [JOB_GROUP] nvarchar(150) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [FIRED_TIME] bigint NOT NULL,
  [RUN_TIME] bigint NOT NULL,
  [SUCCEEDED] bit NOT NULL,
  [ERROR_MESSAGE] nvarchar(1000) NULL,
  [RETRY_ATTEMPT] int NOT NULL DEFAULT 0,
  [RETRY_SCHEDULED] bit NOT NULL DEFAULT 0,
  [EXECUTION_LOG] nvarchar(max) NULL,
  [RESULT] int NULL,
  [SUMMARY] nvarchar(1000) NULL,
  [METRICS] nvarchar(max) NULL,
  [MANUAL] bit NULL,
  [FIRE_INSTANCE_ID] nvarchar(140) NULL,
  [JOB_INPUT] nvarchar(max) NULL,
  [JOB_INPUT_TOO_LARGE] bit NULL,
  [DUE_TIME] bigint NULL,
  [START_DELAY] bigint NULL,
  [ORIGIN] int NULL,
  [EXCEPTION_TYPE] nvarchar(200) NULL,
  [REQUESTED_BY] nvarchar(200) NULL,
  [ITEMS] nvarchar(max) NULL,
  [ITEM_COUNT] int NULL,
  [FAILED_ITEM_COUNT] int NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_MISFIRE_HISTORY]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_MISFIRE_HISTORY] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [ENTRY_ID] nvarchar(140) NOT NULL,
  [INSTANCE_NAME] nvarchar(200) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [JOB_NAME] nvarchar(150) NULL,
  [JOB_GROUP] nvarchar(150) NULL,
  [MISFIRE_TIME] bigint NOT NULL,
  [SCHED_TIME] bigint NULL,
  [REASON] int NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_JOB_STATUS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_JOB_STATUS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [JOB_GROUP] nvarchar(150) NOT NULL,
  [JOB_NAME] nvarchar(150) NOT NULL,
  [FIRST_FIRED_TIME] bigint NOT NULL,
  [LAST_FIRED_TIME] bigint NOT NULL,
  [LAST_RESULT] int NOT NULL,
  [LAST_RUN_TIME] bigint NOT NULL,
  [LAST_INSTANCE_NAME] nvarchar(200) NOT NULL,
  [LAST_ENTRY_ID] nvarchar(140) NULL,
  [LAST_SUMMARY] nvarchar(1000) NULL,
  [LAST_SUCCESS_TIME] bigint NULL,
  [LAST_FAILURE_TIME] bigint NULL,
  [LAST_FAILURE_MESSAGE] nvarchar(1000) NULL,
  [CONSECUTIVE_FAILURES] int NOT NULL DEFAULT 0,
  [RUN_COUNT] bigint NOT NULL DEFAULT 0,
  [FAILURE_COUNT] bigint NOT NULL DEFAULT 0
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_TRIGGER_STATUS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_TRIGGER_STATUS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [FIRST_FIRED_TIME] bigint NOT NULL,
  [LAST_FIRED_TIME] bigint NOT NULL,
  [LAST_RESULT] int NOT NULL,
  [LAST_RUN_TIME] bigint NOT NULL,
  [LAST_INSTANCE_NAME] nvarchar(200) NOT NULL,
  [LAST_ENTRY_ID] nvarchar(140) NULL,
  [LAST_SUMMARY] nvarchar(1000) NULL,
  [LAST_SUCCESS_TIME] bigint NULL,
  [LAST_FAILURE_TIME] bigint NULL,
  [LAST_FAILURE_MESSAGE] nvarchar(1000) NULL,
  [CONSECUTIVE_FAILURES] int NOT NULL DEFAULT 0,
  [RUN_COUNT] bigint NOT NULL DEFAULT 0,
  [FAILURE_COUNT] bigint NOT NULL DEFAULT 0
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_CALENDARS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_CALENDARS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [CALENDAR_NAME] nvarchar(200) NOT NULL,
  [CALENDAR] varbinary(max) NOT NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_CRON_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_CRON_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [CRON_EXPRESSION] nvarchar(120) NOT NULL,
  [TIME_ZONE_ID] nvarchar(80) 
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_FIRED_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_FIRED_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [ENTRY_ID] nvarchar(140) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [INSTANCE_NAME] nvarchar(200) NOT NULL,
  [FIRED_TIME] bigint NOT NULL,
  [SCHED_TIME] bigint NOT NULL,
  [PRIORITY] int NOT NULL,
  [STATE] nvarchar(16) NOT NULL,
  [JOB_NAME] nvarchar(150) NULL,
  [JOB_GROUP] nvarchar(150) NULL,
  [IS_NONCONCURRENT] bit NULL,
  [REQUESTS_RECOVERY] bit NULL,
  [EXECUTION_GROUP] nvarchar(200) NULL,
  [PROGRESS] int NULL,
  [PROGRESS_MESSAGE] nvarchar(250) NULL,
  [INTERRUPT_REQUESTED_TIME] bigint NULL,
  [OCCURRENCE_TIME] bigint NULL,
  [RETRY_ATTEMPT] int NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_PAUSED_TRIGGER_GRPS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_PAUSED_TRIGGER_GRPS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [PAUSE_REASON] nvarchar(250) NULL,
  [PAUSED_BY] nvarchar(200) NULL,
  [PAUSED_AT] bigint NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_PAUSED_JOB_GRPS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_PAUSED_JOB_GRPS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [JOB_GROUP] nvarchar(150) NOT NULL,
  [PAUSE_REASON] nvarchar(250) NULL,
  [PAUSED_BY] nvarchar(200) NULL,
  [PAUSED_AT] bigint NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_SCHEDULER_STATE]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_SCHEDULER_STATE] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [INSTANCE_NAME] nvarchar(200) NOT NULL,
  [LAST_CHECKIN_TIME] bigint NOT NULL,
  [CHECKIN_INTERVAL] bigint NOT NULL,
  [QUARTZ_VERSION] nvarchar(20) NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_LOCKS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_LOCKS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [LOCK_NAME] nvarchar(40) NOT NULL 
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_JOB_DETAILS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_JOB_DETAILS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [JOB_NAME] nvarchar(150) NOT NULL,
  [JOB_GROUP] nvarchar(150) NOT NULL,
  [DESCRIPTION] nvarchar(250) NULL,
  [JOB_CLASS_NAME] nvarchar(250) NOT NULL,
  [IS_DURABLE] bit NOT NULL,
  [IS_NONCONCURRENT] bit NOT NULL,
  [IS_UPDATE_DATA] bit NOT NULL,
  [REQUESTS_RECOVERY] bit NOT NULL,
  [JOB_DATA] varbinary(max) NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_SIMPLE_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_SIMPLE_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [REPEAT_COUNT] int NOT NULL,
  [REPEAT_INTERVAL] bigint NOT NULL,
  [TIMES_TRIGGERED] int NOT NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_SIMPROP_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_SIMPROP_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [STR_PROP_1] nvarchar(512) NULL,
  [STR_PROP_2] nvarchar(512) NULL,
  [STR_PROP_3] nvarchar(512) NULL,
  [INT_PROP_1] int NULL,
  [INT_PROP_2] int NULL,
  [LONG_PROP_1] bigint NULL,
  [LONG_PROP_2] bigint NULL,
  [DEC_PROP_1] numeric(13,4) NULL,
  [DEC_PROP_2] numeric(13,4) NULL,
  [BOOL_PROP_1] bit NULL,
  [BOOL_PROP_2] bit NULL,
  [TIME_ZONE_ID] nvarchar(80) NULL 
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_BLOB_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_BLOB_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [BLOB_DATA] varbinary(max) NULL
);
END
GO

IF OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]', N'U') IS NULL
BEGIN
CREATE TABLE [dbo].[QRTZ_TRIGGERS] (
  [SCHED_NAME] nvarchar(120) NOT NULL,
  [TRIGGER_NAME] nvarchar(150) NOT NULL,
  [TRIGGER_GROUP] nvarchar(150) NOT NULL,
  [JOB_NAME] nvarchar(150) NOT NULL,
  [JOB_GROUP] nvarchar(150) NOT NULL,
  [DESCRIPTION] nvarchar(250) NULL,
  [NEXT_FIRE_TIME] bigint NULL,
  [PREV_FIRE_TIME] bigint NULL,
  [PRIORITY] int NULL,
  [TRIGGER_STATE] nvarchar(16) NOT NULL,
  [TRIGGER_TYPE] nvarchar(8) NOT NULL,
  [START_TIME] bigint NOT NULL,
  [END_TIME] bigint NULL,
  [CALENDAR_NAME] nvarchar(200) NULL,
  [MISFIRE_INSTR] int NULL,
  [MISFIRE_ORIG_FIRE_TIME] bigint NULL,
  [EXECUTION_GROUP] nvarchar(200) NULL,
  [PREFERRED_NODE] nvarchar(200) NULL,
  [PREFERRED_NODE_AUTO] bit NOT NULL DEFAULT 0,
  [RETRY_POLICY] nvarchar(250) NULL,
  [RETRY_ATTEMPT] int NULL,
  [CONTINUES_TRIGGER_NAME] nvarchar(150) NULL,
  [CONTINUES_TRIGGER_GROUP] nvarchar(150) NULL,
  [CONTINUATION_CONDITION] int NULL,
  [OVERLAP_POLICY] int NULL,
  [PAUSE_REASON] nvarchar(250) NULL,
  [PAUSED_BY] nvarchar(200) NULL,
  [PAUSED_AT] bigint NULL,
  [MISFIRE_THRESHOLD] bigint NULL,
  [FIXED_DELAY] bit NULL,
  [JOB_DATA] varbinary(max) NULL
);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_EXECUTION_HISTORY' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_EXECUTION_HISTORY] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_EXECUTION_HISTORY] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [ENTRY_ID]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_MISFIRE_HISTORY' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_MISFIRE_HISTORY]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_MISFIRE_HISTORY] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_MISFIRE_HISTORY] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [ENTRY_ID]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_JOB_STATUS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_JOB_STATUS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_JOB_STATUS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_JOB_STATUS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [JOB_GROUP],
    [JOB_NAME]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_TRIGGER_STATUS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGER_STATUS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_TRIGGER_STATUS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_TRIGGER_STATUS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_GROUP],
    [TRIGGER_NAME]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_CALENDARS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_CALENDARS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_CALENDARS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_CALENDARS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [CALENDAR_NAME]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_CRON_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_CRON_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_CRON_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_CRON_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_FIRED_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_FIRED_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_FIRED_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_FIRED_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [ENTRY_ID]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_PAUSED_TRIGGER_GRPS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_PAUSED_TRIGGER_GRPS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_PAUSED_TRIGGER_GRPS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_PAUSED_TRIGGER_GRPS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_PAUSED_JOB_GRPS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_PAUSED_JOB_GRPS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_PAUSED_JOB_GRPS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_PAUSED_JOB_GRPS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [JOB_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_SCHEDULER_STATE' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_SCHEDULER_STATE]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_SCHEDULER_STATE] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_SCHEDULER_STATE] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [INSTANCE_NAME]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_LOCKS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_LOCKS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_LOCKS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_LOCKS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [LOCK_NAME]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_JOB_DETAILS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_JOB_DETAILS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_JOB_DETAILS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_JOB_DETAILS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [JOB_NAME],
    [JOB_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_SIMPLE_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_SIMPLE_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_SIMPLE_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_SIMPLE_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_SIMPROP_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_SIMPROP_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_SIMPROP_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_SIMPROP_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'PK_QRTZ_BLOB_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_BLOB_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_BLOB_TRIGGERS] WITH NOCHECK ADD
  CONSTRAINT [PK_QRTZ_BLOB_TRIGGERS] PRIMARY KEY  CLUSTERED
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'FK_QRTZ_CRON_TRIGGERS_QRTZ_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_CRON_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_CRON_TRIGGERS] ADD
  CONSTRAINT [FK_QRTZ_CRON_TRIGGERS_QRTZ_TRIGGERS] FOREIGN KEY
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) REFERENCES [dbo].[QRTZ_TRIGGERS] (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) ON DELETE CASCADE;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'FK_QRTZ_SIMPLE_TRIGGERS_QRTZ_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_SIMPLE_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_SIMPLE_TRIGGERS] ADD
  CONSTRAINT [FK_QRTZ_SIMPLE_TRIGGERS_QRTZ_TRIGGERS] FOREIGN KEY
  (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) REFERENCES [dbo].[QRTZ_TRIGGERS] (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) ON DELETE CASCADE;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'FK_QRTZ_SIMPROP_TRIGGERS_QRTZ_TRIGGERS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_SIMPROP_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_SIMPROP_TRIGGERS] ADD
  CONSTRAINT [FK_QRTZ_SIMPROP_TRIGGERS_QRTZ_TRIGGERS] FOREIGN KEY
  (
	[SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) REFERENCES [dbo].[QRTZ_TRIGGERS] (
    [SCHED_NAME],
    [TRIGGER_NAME],
    [TRIGGER_GROUP]
  ) ON DELETE CASCADE;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE name = N'FK_QRTZ_TRIGGERS_QRTZ_JOB_DETAILS' AND parent_object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
ALTER TABLE [dbo].[QRTZ_TRIGGERS] ADD
  CONSTRAINT [FK_QRTZ_TRIGGERS_QRTZ_JOB_DETAILS] FOREIGN KEY
  (
    [SCHED_NAME],
    [JOB_NAME],
    [JOB_GROUP]
  ) REFERENCES [dbo].[QRTZ_JOB_DETAILS] (
    [SCHED_NAME],
    [JOB_NAME],
    [JOB_GROUP]
  );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_J_G_N' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_JOB_DETAILS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_J_G_N]                 ON [dbo].[QRTZ_JOB_DETAILS](SCHED_NAME, JOB_GROUP, JOB_NAME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_T_J' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_T_J]                   ON [dbo].[QRTZ_TRIGGERS](SCHED_NAME, JOB_NAME, JOB_GROUP);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_T_G_N' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_T_G_N]                 ON [dbo].[QRTZ_TRIGGERS](SCHED_NAME, TRIGGER_GROUP, TRIGGER_NAME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_T_C' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_T_C]                   ON [dbo].[QRTZ_TRIGGERS](SCHED_NAME, CALENDAR_NAME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_T_NFT_ST' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_T_NFT_ST]              ON [dbo].[QRTZ_TRIGGERS](SCHED_NAME, TRIGGER_STATE, NEXT_FIRE_TIME ASC, PRIORITY DESC, MISFIRE_INSTR);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_FT_INST_JOB_REQ_RCVRY' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_FIRED_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_FT_INST_JOB_REQ_RCVRY] ON [dbo].[QRTZ_FIRED_TRIGGERS](SCHED_NAME, INSTANCE_NAME, REQUESTS_RECOVERY);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_FT_J_G' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_FIRED_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_FT_J_G]                ON [dbo].[QRTZ_FIRED_TRIGGERS](SCHED_NAME, JOB_NAME, JOB_GROUP);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_FT_T_G' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_FIRED_TRIGGERS]'))
BEGIN
CREATE INDEX [IDX_QRTZ_FT_T_G]                ON [dbo].[QRTZ_FIRED_TRIGGERS](SCHED_NAME, TRIGGER_NAME, TRIGGER_GROUP);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_EH_FIRED_TIME' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_EH_FIRED_TIME]         ON [dbo].[QRTZ_EXECUTION_HISTORY](SCHED_NAME, FIRED_TIME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_EH_INST' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_EH_INST]               ON [dbo].[QRTZ_EXECUTION_HISTORY](SCHED_NAME, INSTANCE_NAME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_EH_JOB_TIME' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_EH_JOB_TIME]           ON [dbo].[QRTZ_EXECUTION_HISTORY](SCHED_NAME, JOB_GROUP, JOB_NAME, FIRED_TIME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_EH_FIRE_INST' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_EH_FIRE_INST]          ON [dbo].[QRTZ_EXECUTION_HISTORY](SCHED_NAME, FIRE_INSTANCE_ID);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_EH_TRIG_TIME' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_EXECUTION_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_EH_TRIG_TIME]          ON [dbo].[QRTZ_EXECUTION_HISTORY](SCHED_NAME, TRIGGER_GROUP, TRIGGER_NAME, FIRED_TIME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_MH_MISFIRE_TIME' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_MISFIRE_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_MH_MISFIRE_TIME]       ON [dbo].[QRTZ_MISFIRE_HISTORY](SCHED_NAME, MISFIRE_TIME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_MH_INST' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_MISFIRE_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_MH_INST]               ON [dbo].[QRTZ_MISFIRE_HISTORY](SCHED_NAME, INSTANCE_NAME);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IDX_QRTZ_MH_TRIG_TIME' AND object_id = OBJECT_ID(N'[dbo].[QRTZ_MISFIRE_HISTORY]'))
BEGIN
CREATE INDEX [IDX_QRTZ_MH_TRIG_TIME]          ON [dbo].[QRTZ_MISFIRE_HISTORY](SCHED_NAME, TRIGGER_GROUP, TRIGGER_NAME, MISFIRE_TIME);
END
GO


-- =============================================================================
-- PHASE B (REQ-SYS-03 / REQ-REM-01 / REQ-SYS-05): TenantSettings, ExcelBatchJobs, TicketComments (IDEMPOTENT)
-- =============================================================================
IF OBJECT_ID('security.TenantSettings', 'U') IS NULL
BEGIN
    CREATE TABLE security.TenantSettings (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        TenantId UNIQUEIDENTIFIER NOT NULL,
        NegativeSpikeThreshold INT NULL,
        NegativeSpikeWindowMinutes INT NULL,
        TelegramBotTokenEncrypted NVARCHAR(MAX) NULL,
        TelegramChatId NVARCHAR(100) NULL,
        WebhookUrl NVARCHAR(500) NULL,
        WeeklyDigestEnabled BIT NULL,
        WeeklyDigestDayOfWeek NVARCHAR(20) NULL,
        WeeklyDigestHour INT NULL,
        WeeklyDigestMinute INT NULL,
        WeeklyDigestRecipientsJson NVARCHAR(MAX) NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE UNIQUE INDEX IX_TenantSettings_TenantId ON security.TenantSettings(TenantId);
END
GO

IF OBJECT_ID('inference.ExcelBatchJobs', 'U') IS NULL
BEGIN
    CREATE TABLE inference.ExcelBatchJobs (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        TenantId UNIQUEIDENTIFIER NOT NULL,
        FileName NVARCHAR(255) NOT NULL,
        StoreId UNIQUEIDENTIFIER NOT NULL,
        StoreName NVARCHAR(200) NULL,
        TotalRows INT NOT NULL DEFAULT 0,
        Status NVARCHAR(30) NOT NULL DEFAULT 'PROCESSING',
        ReviewIdsJson NVARCHAR(MAX) NOT NULL DEFAULT '[]',
        ErrorMessage NVARCHAR(MAX) NULL,
        CompletedAt DATETIMEOFFSET NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_ExcelBatchJobs_TenantId ON inference.ExcelBatchJobs(TenantId);
    CREATE INDEX IX_ExcelBatchJobs_Status ON inference.ExcelBatchJobs(Status);
END
GO

IF OBJECT_ID('engagement.TicketComments', 'U') IS NULL
BEGIN
    CREATE TABLE engagement.TicketComments (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        TenantId UNIQUEIDENTIFIER NOT NULL,
        TicketId UNIQUEIDENTIFIER NOT NULL,
        AuthorUserId UNIQUEIDENTIFIER NOT NULL,
        AuthorName NVARCHAR(200) NOT NULL,
        Content NVARCHAR(2000) NOT NULL,
        IsInternal BIT NOT NULL DEFAULT 1,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        UpdatedAt DATETIMEOFFSET NULL
    );
    CREATE INDEX IX_TicketComments_Tenant_Ticket ON engagement.TicketComments(TenantId, TicketId, CreatedAt);
END
GO