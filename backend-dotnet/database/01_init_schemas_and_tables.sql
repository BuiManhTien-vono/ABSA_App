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
    EXEC(N'ALTER TABLE coresync.Reviews DROP CONSTRAINT ' + QUOTENAME(@uqReviewConstraint) + N';');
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
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Tickets_TenantId_ReviewId' AND object_id = OBJECT_ID('engagement.Tickets'))
    CREATE UNIQUE INDEX IX_Tickets_TenantId_ReviewId ON engagement.Tickets(TenantId, ReviewId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ReviewResponses_TenantId_ReviewId_Auto' AND object_id = OBJECT_ID('engagement.ReviewResponses'))
    CREATE UNIQUE INDEX IX_ReviewResponses_TenantId_ReviewId_Auto ON engagement.ReviewResponses(TenantId, ReviewId) WHERE [ResponseType] = 'AUTOMATIC';
GO
