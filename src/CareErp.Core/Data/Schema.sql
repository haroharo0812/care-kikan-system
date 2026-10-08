-- 高齢者ケア事業 基幹システム スキーマ
-- 何度流しても壊れないよう、すべて「無ければ作る」で書く。GO 区切りでアプリが分割実行する。

/* ============ マスタ ============ */

IF OBJECT_ID('dbo.M_Setting') IS NULL
CREATE TABLE dbo.M_Setting (
    SettingKey   NVARCHAR(50)  NOT NULL PRIMARY KEY,
    SettingValue NVARCHAR(400) NOT NULL,
    Description  NVARCHAR(400) NULL
);
GO

-- 介護サービス種類(サービス種類コード2桁)
IF OBJECT_ID('dbo.M_ServiceType') IS NULL
CREATE TABLE dbo.M_ServiceType (
    ServiceTypeCode CHAR(2)       NOT NULL PRIMARY KEY,
    Name            NVARCHAR(50)  NOT NULL,
    Category        NVARCHAR(10)  NOT NULL,          -- 居宅 / 施設 / 居住系 / 支援
    LaborRatio      INT           NOT NULL,          -- 地域区分の人件費割合 70/55/45
    LimitApplies    BIT           NOT NULL,          -- 区分支給限度基準額の対象か
    CopayApplies    BIT           NOT NULL,          -- 利用者負担があるか(居宅介護支援は10割給付)
    ComplianceGroup NVARCHAR(4)   NOT NULL           -- 委員会・研修頻度の区分 施設 / 居宅
);
GO

-- 介護職員等処遇改善加算の加算率(適用開始月ごとの履歴)
IF OBJECT_ID('dbo.M_TreatmentRate') IS NULL
CREATE TABLE dbo.M_TreatmentRate (
    TreatmentRateId INT IDENTITY PRIMARY KEY,
    ServiceTypeCode CHAR(2)      NOT NULL REFERENCES dbo.M_ServiceType(ServiceTypeCode),
    Grade           NVARCHAR(4)  NOT NULL,   -- Ⅰ/Ⅱ/Ⅲ/Ⅳ(〜R8.5)、Ⅰイ/Ⅰロ/Ⅱイ/Ⅱロ/Ⅲ/Ⅳ(R8.6〜)、一律
    EffectiveFrom   CHAR(6)      NOT NULL,   -- 適用開始のサービス提供月 yyyyMM
    Rate            DECIMAL(5,3) NOT NULL,
    CONSTRAINT UQ_M_TreatmentRate UNIQUE (ServiceTypeCode, Grade, EffectiveFrom)
);
GO

-- 指定権者ごとの記録保存ルール(基準条例で年数・起算日が異なる)
IF OBJECT_ID('dbo.M_RetentionRule') IS NULL
CREATE TABLE dbo.M_RetentionRule (
    Municipality NVARCHAR(50)  NOT NULL PRIMARY KEY,   -- 指定権者名(事業所マスタの指定権者と一致させる)。'(既定)' は該当なしの場合
    Years        INT           NOT NULL,
    StartBasis   NVARCHAR(20)  NOT NULL,               -- 完結の日 / 契約終了日 / サービス提供日
    Basis        NVARCHAR(400) NOT NULL
);
GO

-- 地域区分別 1単位の単価
IF OBJECT_ID('dbo.M_AreaUnitPrice') IS NULL
CREATE TABLE dbo.M_AreaUnitPrice (
    AreaPriceId INT IDENTITY NOT NULL UNIQUE,
    AreaGrade  INT          NOT NULL,   -- 1〜7=1級地〜7級地, 8=その他
    LaborRatio INT          NOT NULL,
    UnitPrice  DECIMAL(6,2) NOT NULL,
    CONSTRAINT PK_M_AreaUnitPrice PRIMARY KEY (AreaGrade, LaborRatio)
);
GO

-- 区分支給限度基準額(単位/月)
IF OBJECT_ID('dbo.M_CareLevel') IS NULL
CREATE TABLE dbo.M_CareLevel (
    CareLevel   NVARCHAR(10) NOT NULL PRIMARY KEY,   -- 要支援1 … 要介護5, 事業対象者
    SortNo      INT          NOT NULL,
    LimitUnits  INT          NOT NULL
);
GO

-- 介護給付費単位数表(サービスコード)
IF OBJECT_ID('dbo.M_ServiceCode') IS NULL
CREATE TABLE dbo.M_ServiceCode (
    ServiceCodeId   INT IDENTITY PRIMARY KEY,
    ServiceTypeCode CHAR(2)       NOT NULL REFERENCES dbo.M_ServiceType(ServiceTypeCode),
    ItemCode        CHAR(4)       NOT NULL,
    Name            NVARCHAR(100) NOT NULL,
    Units           INT           NOT NULL,
    UnitBasis       NVARCHAR(4)   NOT NULL,          -- 回 / 日 / 月
    CareLevel       NVARCHAR(10)  NULL,              -- 要介護度ごとに単位が違うもの
    IsActive        BIT           NOT NULL DEFAULT 1,
    CONSTRAINT UQ_M_ServiceCode UNIQUE (ServiceTypeCode, ItemCode)
);
GO

-- 事業所
IF OBJECT_ID('dbo.M_Office') IS NULL
CREATE TABLE dbo.M_Office (
    OfficeId          INT IDENTITY PRIMARY KEY,
    OfficeNo          CHAR(10)      NOT NULL UNIQUE,   -- 介護保険事業所番号
    Name              NVARCHAR(100) NOT NULL,
    ServiceTypeCode   CHAR(2)       NOT NULL REFERENCES dbo.M_ServiceType(ServiceTypeCode),
    Municipality      NVARCHAR(50)  NOT NULL,          -- 指定権者/所在市町村
    AreaGrade         INT           NOT NULL DEFAULT 8,
    TreatmentGrade    NVARCHAR(4)   NOT NULL DEFAULT N'なし', -- 処遇改善加算の届出区分
    Capacity          INT           NULL,              -- 定員
    DesignationDate   DATE          NOT NULL,
    DesignationExpiry DATE          NOT NULL,          -- 指定の有効期間(6年)
    FullTimeHours     DECIMAL(5,2)  NOT NULL DEFAULT 40, -- 常勤の週所定労働時間
    Address           NVARCHAR(200) NULL,
    Phone             NVARCHAR(20)  NULL,
    ManagerName       NVARCHAR(50)  NULL,
    IsActive          BIT           NOT NULL DEFAULT 1
);
GO

-- 人員基準(常勤換算の最低ライン)
IF OBJECT_ID('dbo.M_StaffingRule') IS NULL
CREATE TABLE dbo.M_StaffingRule (
    RuleId          INT IDENTITY PRIMARY KEY,
    ServiceTypeCode CHAR(2)       NOT NULL REFERENCES dbo.M_ServiceType(ServiceTypeCode),
    JobRole         NVARCHAR(30)  NOT NULL,   -- 職種(複数職種の合算は「介護職員+看護職員」のように + でつなぐ)
    MinFte          DECIMAL(6,2)  NOT NULL,   -- 固定の最低人数(常勤換算)
    ClientsPerStaff DECIMAL(6,2)  NULL,       -- 利用者◯人に1人(ある場合は MinFte と大きい方)
    Method          NVARCHAR(10)  NOT NULL DEFAULT N'常勤換算',  -- 常勤換算 / 員数(当月に従事した実人数)
    Basis           NVARCHAR(400) NOT NULL    -- 根拠
);
GO

-- 運営基準上の定期実施義務(委員会・研修・訓練・指針見直し)
IF OBJECT_ID('dbo.M_ComplianceRule') IS NULL
CREATE TABLE dbo.M_ComplianceRule (
    RuleCode        NVARCHAR(30)  NOT NULL PRIMARY KEY,
    Kind            NVARCHAR(10)  NOT NULL,     -- 委員会 / 研修 / 訓練 / 指針
    Subject         NVARCHAR(50)  NOT NULL,     -- 実績テーブルの種別と一致させる
    Category        NVARCHAR(10)  NOT NULL,     -- 施設 / 居宅 / 全て
    IntervalMonths  INT           NOT NULL,     -- この月数以内に1回以上
    Penalty         NVARCHAR(200) NULL,         -- 未実施時の減算等
    Basis           NVARCHAR(400) NOT NULL
);
GO

-- 職員
IF OBJECT_ID('dbo.M_Staff') IS NULL
CREATE TABLE dbo.M_Staff (
    StaffId           INT IDENTITY PRIMARY KEY,
    StaffCode         NVARCHAR(10)  NOT NULL UNIQUE,
    Name              NVARCHAR(50)  NOT NULL,
    Kana              NVARCHAR(50)  NULL,
    OfficeId          INT           NOT NULL REFERENCES dbo.M_Office(OfficeId),
    JobRole           NVARCHAR(30)  NOT NULL,   -- 管理者 / サービス提供責任者 / 介護職員 / 看護職員 / 生活相談員 / 介護支援専門員 / 機能訓練指導員 / 計画作成担当者 / 事務員
    EmploymentType    NVARCHAR(10)  NOT NULL,   -- 常勤専従 / 常勤兼務 / 非常勤
    Qualification     NVARCHAR(200) NULL,       -- 介護福祉士, 実務者研修 等
    DementiaBasicTraining BIT       NOT NULL DEFAULT 0, -- 認知症介護基礎研修(無資格者は受講義務)
    CareManagerNo     NVARCHAR(10)  NULL,       -- 介護支援専門員登録番号
    CareManagerExpiry DATE          NULL,       -- 介護支援専門員証の有効期間満了日(5年)
    HireDate          DATE          NOT NULL,
    RetireDate        DATE          NULL,
    LoginId           NVARCHAR(30)  NULL,
    PasswordHash      NVARCHAR(200) NULL,
    AppRole           NVARCHAR(10)  NOT NULL DEFAULT N'職員',  -- 管理者 / 事業所長 / 職員 / 事務
    FailedLogins      INT           NOT NULL DEFAULT 0,
    LockedUntil       DATETIME2     NULL
);
GO

-- ログインIDは未設定(NULL)の職員が多数いるため、NULL を除いて一意にする
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_M_Staff_LoginId')
CREATE UNIQUE INDEX UX_M_Staff_LoginId ON dbo.M_Staff(LoginId) WHERE LoginId IS NOT NULL;
GO

/* ============ 利用者 ============ */

IF OBJECT_ID('dbo.T_Client') IS NULL
CREATE TABLE dbo.T_Client (
    ClientId         INT IDENTITY PRIMARY KEY,
    ClientCode       NVARCHAR(10)  NOT NULL UNIQUE,
    Name             NVARCHAR(50)  NOT NULL,
    Kana             NVARCHAR(50)  NULL,
    BirthDate        DATE          NOT NULL,
    Gender           NVARCHAR(2)   NOT NULL,
    Address          NVARCHAR(200) NULL,
    Phone            NVARCHAR(20)  NULL,
    InsurerNo        CHAR(6)       NOT NULL,     -- 保険者番号
    InsuredNo        CHAR(10)      NOT NULL,     -- 被保険者番号
    CareLevel        NVARCHAR(10)  NOT NULL REFERENCES dbo.M_CareLevel(CareLevel),
    CertStart        DATE          NOT NULL,     -- 認定有効期間 開始
    CertEnd          DATE          NOT NULL,     -- 認定有効期間 終了
    CopayRate        INT           NOT NULL DEFAULT 1,  -- 利用者負担割合 1/2/3 割
    CopayCertEnd     DATE          NULL,         -- 負担割合証の有効期限(毎年7/31)
    CareManagerOffice NVARCHAR(100) NULL,        -- 担当居宅介護支援事業所
    CareManagerName  NVARCHAR(50)  NULL,
    EmergencyContact NVARCHAR(200) NULL,
    Status           NVARCHAR(10)  NOT NULL DEFAULT N'利用中', -- 利用中 / 入院中 / 休止 / 終了
    StartDate        DATE          NOT NULL,
    EndDate          DATE          NULL,
    Notes            NVARCHAR(1000) NULL,
    CONSTRAINT UQ_T_Client_Insured UNIQUE (InsurerNo, InsuredNo)
);
GO

-- 契約・重要事項説明・個人情報利用同意
IF OBJECT_ID('dbo.T_Contract') IS NULL
CREATE TABLE dbo.T_Contract (
    ContractId           INT IDENTITY PRIMARY KEY,
    ClientId             INT           NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId             INT           NOT NULL REFERENCES dbo.M_Office(OfficeId),
    ImportantExplainedOn DATE          NOT NULL,     -- 重要事項説明日
    ContractDate         DATE          NOT NULL,     -- 契約(同意)日
    SignedBy             NVARCHAR(50)  NOT NULL,     -- 署名者(本人/代理人)
    Relation             NVARCHAR(20)  NULL,         -- 代理人の続柄
    PrivacyConsent       BIT           NOT NULL DEFAULT 0, -- 個人情報使用同意(サービス担当者会議等)
    EndDate              DATE          NULL,
    EndReason            NVARCHAR(200) NULL
);
GO

/* ============ 計画・記録 ============ */

IF OBJECT_ID('dbo.T_CarePlan') IS NULL
CREATE TABLE dbo.T_CarePlan (
    PlanId          INT IDENTITY PRIMARY KEY,
    ClientId        INT            NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId        INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    PlanType        NVARCHAR(30)   NOT NULL,   -- 居宅サービス計画 / 施設サービス計画 / 訪問介護計画 / 通所介護計画 / 認知症対応型共同生活介護計画
    StaffId         INT            NULL REFERENCES dbo.M_Staff(StaffId), -- 作成者
    CreatedOn       DATE           NOT NULL,
    PeriodStart     DATE           NOT NULL,
    PeriodEnd       DATE           NOT NULL,
    Needs           NVARCHAR(1000) NULL,       -- 課題(ニーズ)
    LongTermGoal    NVARCHAR(500)  NULL,
    ShortTermGoal   NVARCHAR(500)  NULL,
    ServiceContent  NVARCHAR(1000) NULL,
    MeetingOn       DATE           NULL,       -- サービス担当者会議
    ExplainedOn     DATE           NULL,       -- 利用者・家族への説明
    ConsentOn       DATE           NULL,       -- 同意
    DeliveredOn     DATE           NULL,       -- 交付
    Status          NVARCHAR(10)   NOT NULL DEFAULT N'原案'  -- 原案 / 確定 / 終了
);
GO

IF OBJECT_ID('dbo.T_Monitoring') IS NULL
CREATE TABLE dbo.T_Monitoring (
    MonitoringId  INT IDENTITY PRIMARY KEY,
    ClientId      INT            NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId      INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    PlanId        INT            NULL REFERENCES dbo.T_CarePlan(PlanId),
    StaffId       INT            NULL REFERENCES dbo.M_Staff(StaffId),
    MonitoredOn   DATE           NOT NULL,
    Method        NVARCHAR(10)   NOT NULL,     -- 居宅訪問 / テレビ電話 / 事業所内
    GoalStatus    NVARCHAR(500)  NULL,
    Content       NVARCHAR(1000) NULL,
    NeedsReview   BIT            NOT NULL DEFAULT 0   -- 計画見直しが必要
);
GO

-- サービス提供記録(実績)。請求計算の元データ
IF OBJECT_ID('dbo.T_ServiceRecord') IS NULL
CREATE TABLE dbo.T_ServiceRecord (
    RecordId      INT IDENTITY PRIMARY KEY,
    ClientId      INT            NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId      INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    ServiceDate   DATE           NOT NULL,
    StartTime     TIME(0)        NULL,
    EndTime       TIME(0)        NULL,
    ServiceCodeId INT            NOT NULL REFERENCES dbo.M_ServiceCode(ServiceCodeId),
    Quantity      INT            NOT NULL DEFAULT 1,
    StaffId       INT            NULL REFERENCES dbo.M_Staff(StaffId),
    Temperature   DECIMAL(4,1)   NULL,
    BpHigh        INT            NULL,
    BpLow         INT            NULL,
    Content       NVARCHAR(1000) NULL,
    CreatedAt     DATETIME2      NOT NULL DEFAULT SYSDATETIME(),
    CreatedBy     NVARCHAR(30)   NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_T_ServiceRecord_Month')
CREATE INDEX IX_T_ServiceRecord_Month ON dbo.T_ServiceRecord(ServiceDate, ClientId);
GO

-- 月次の請求計算結果(事業所×利用者)
IF OBJECT_ID('dbo.T_Billing') IS NULL
CREATE TABLE dbo.T_Billing (
    BillingId        INT IDENTITY PRIMARY KEY,
    ServiceMonth     CHAR(6)       NOT NULL,   -- yyyyMM サービス提供月
    ClientId         INT           NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId         INT           NOT NULL REFERENCES dbo.M_Office(OfficeId),
    BaseUnits        INT           NOT NULL,   -- 基本+加算(限度額対象)の単位
    OverLimitUnits   INT           NOT NULL,   -- 区分支給限度基準額を超えた単位(全額自己負担)
    TreatmentUnits   INT           NOT NULL,   -- 処遇改善加算(限度額管理の対象外)
    InsuredUnits     INT           NOT NULL,   -- 保険対象単位数
    UnitPrice        DECIMAL(6,2)  NOT NULL,
    TotalCost        INT           NOT NULL,   -- 費用総額(保険対象分)
    InsuranceClaim   INT           NOT NULL,   -- 保険請求額(国保連)
    Copay            INT           NOT NULL,   -- 利用者負担(1〜3割)
    OverLimitCharge  INT           NOT NULL,   -- 限度超過分の利用者負担(10割)
    Status           NVARCHAR(10)  NOT NULL DEFAULT N'計算済',  -- 計算済 / 確定 / 請求済
    CalculatedAt     DATETIME2     NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_T_Billing UNIQUE (ServiceMonth, ClientId, OfficeId)
);
GO

/* ============ リスク管理・権利擁護 ============ */

-- 事故・ヒヤリハット・虐待疑い
IF OBJECT_ID('dbo.T_Incident') IS NULL
CREATE TABLE dbo.T_Incident (
    IncidentId          INT IDENTITY PRIMARY KEY,
    OfficeId            INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    ClientId            INT            NULL REFERENCES dbo.T_Client(ClientId),
    Kind                NVARCHAR(10)   NOT NULL,   -- 事故 / ヒヤリハット / 虐待疑い / 感染症
    Category            NVARCHAR(20)   NOT NULL,   -- 転倒 / 転落 / 誤嚥・窒息 / 誤薬 / 異食 / 離設 / 不明外傷 / その他
    OccurredAt          DATETIME2      NOT NULL,
    Place               NVARCHAR(100)  NULL,
    Severity            NVARCHAR(10)   NOT NULL,   -- なし / 軽度 / 受診 / 入院 / 死亡
    Description         NVARCHAR(2000) NOT NULL,
    ImmediateAction     NVARCHAR(1000) NULL,
    FamilyNotifiedAt    DATETIME2      NULL,
    MunicipalityRequired BIT           NOT NULL DEFAULT 0,  -- 市町村報告対象
    FirstReportOn       DATE           NULL,       -- 第一報
    FinalReportOn       DATE           NULL,       -- 最終報告
    Cause               NVARCHAR(1000) NULL,
    Prevention          NVARCHAR(1000) NULL,       -- 再発防止策
    ReportedBy          INT            NULL REFERENCES dbo.M_Staff(StaffId),
    Status              NVARCHAR(10)   NOT NULL DEFAULT N'対応中'   -- 対応中 / 完了
);
GO

IF OBJECT_ID('dbo.T_Complaint') IS NULL
CREATE TABLE dbo.T_Complaint (
    ComplaintId   INT IDENTITY PRIMARY KEY,
    OfficeId      INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    ClientId      INT            NULL REFERENCES dbo.T_Client(ClientId),
    ReceivedOn    DATE           NOT NULL,
    Channel       NVARCHAR(20)   NOT NULL,   -- 本人 / 家族 / 市町村 / 国保連 / その他
    Content       NVARCHAR(2000) NOT NULL,
    Response      NVARCHAR(2000) NULL,
    ResolvedOn    DATE           NULL,
    StaffId       INT            NULL REFERENCES dbo.M_Staff(StaffId)
);
GO

-- 身体的拘束等の記録(三要件と説明)
IF OBJECT_ID('dbo.T_Restraint') IS NULL
CREATE TABLE dbo.T_Restraint (
    RestraintId      INT IDENTITY PRIMARY KEY,
    ClientId         INT            NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId         INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    Method           NVARCHAR(200)  NOT NULL,   -- 態様
    StartAt          DATETIME2      NOT NULL,
    EndAt            DATETIME2      NULL,
    PlannedEndAt     DATETIME2      NOT NULL,   -- 一時性:解除予定
    Urgency          BIT            NOT NULL,   -- 切迫性
    NonAlternative   BIT            NOT NULL,   -- 非代替性
    Temporary        BIT            NOT NULL,   -- 一時性
    Reason           NVARCHAR(1000) NOT NULL,   -- 緊急やむを得ない理由
    MentalPhysical   NVARCHAR(1000) NULL,       -- その際の心身の状況
    DecidedBy        NVARCHAR(200)  NOT NULL,   -- 判断した体制(個人判断でないこと)
    FamilyExplainedOn DATE          NULL,
    NextReviewOn     DATE           NOT NULL
);
GO

-- 委員会の開催記録
IF OBJECT_ID('dbo.T_Committee') IS NULL
CREATE TABLE dbo.T_Committee (
    CommitteeId  INT IDENTITY PRIMARY KEY,
    OfficeId     INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    Subject      NVARCHAR(50)   NOT NULL,   -- 虐待防止 / 身体拘束適正化 / 感染対策 / 事故防止 / 生産性向上
    HeldOn       DATE           NOT NULL,
    Online       BIT            NOT NULL DEFAULT 0,
    Attendees    NVARCHAR(500)  NULL,
    Minutes      NVARCHAR(2000) NULL,
    SharedOn     DATE           NULL       -- 結果の従業者への周知
);
GO

-- 研修・訓練の実施記録
IF OBJECT_ID('dbo.T_Training') IS NULL
CREATE TABLE dbo.T_Training (
    TrainingId   INT IDENTITY PRIMARY KEY,
    OfficeId     INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    Kind         NVARCHAR(10)   NOT NULL,   -- 研修 / 訓練
    Subject      NVARCHAR(50)   NOT NULL,   -- 虐待防止 / 身体拘束適正化 / 感染症 / BCP / ハラスメント / 認知症ケア / その他
    HeldOn       DATE           NOT NULL,
    Title        NVARCHAR(200)  NOT NULL,
    Participants INT            NOT NULL DEFAULT 0,
    Content      NVARCHAR(2000) NULL
);
GO

-- 指針・計画の整備状況
IF OBJECT_ID('dbo.T_Guideline') IS NULL
CREATE TABLE dbo.T_Guideline (
    GuidelineId   INT IDENTITY PRIMARY KEY,
    OfficeId      INT            NOT NULL REFERENCES dbo.M_Office(OfficeId),
    Subject       NVARCHAR(50)   NOT NULL,   -- 虐待防止 / 身体拘束適正化 / 感染対策 / BCP(感染症) / BCP(自然災害) / ハラスメント
    EstablishedOn DATE           NOT NULL,
    ReviewedOn    DATE           NULL,
    Responsible   NVARCHAR(50)   NULL,       -- 担当者
    Notes         NVARCHAR(500)  NULL
);
GO

-- 勤務実績(常勤換算の計算元)
IF OBJECT_ID('dbo.T_Shift') IS NULL
CREATE TABLE dbo.T_Shift (
    ShiftId   INT IDENTITY PRIMARY KEY,
    StaffId   INT           NOT NULL REFERENCES dbo.M_Staff(StaffId),
    OfficeId  INT           NOT NULL REFERENCES dbo.M_Office(OfficeId),
    WorkDate  DATE          NOT NULL,
    JobRole   NVARCHAR(30)  NOT NULL,   -- 兼務の場合はその日の従事職種
    Hours     DECIMAL(4,2)  NOT NULL,
    CONSTRAINT UQ_T_Shift UNIQUE (StaffId, OfficeId, WorkDate, JobRole)
);
GO

-- LIFE(科学的介護情報システム)へのデータ提出
IF OBJECT_ID('dbo.T_LifeSubmission') IS NULL
CREATE TABLE dbo.T_LifeSubmission (
    SubmissionId INT IDENTITY PRIMARY KEY,
    ClientId     INT           NOT NULL REFERENCES dbo.T_Client(ClientId),
    OfficeId     INT           NOT NULL REFERENCES dbo.M_Office(OfficeId),
    AssessedOn   DATE          NOT NULL,
    SubmittedOn  DATE          NOT NULL,
    AddOnName    NVARCHAR(50)  NOT NULL   -- 科学的介護推進体制加算 等
);
GO

/* ============ 監査 ============ */

IF OBJECT_ID('dbo.T_AuditLog') IS NULL
CREATE TABLE dbo.T_AuditLog (
    LogId     BIGINT IDENTITY PRIMARY KEY,
    LoggedAt  DATETIME2     NOT NULL DEFAULT SYSDATETIME(),
    LoginId   NVARCHAR(30)  NOT NULL,
    Action    NVARCHAR(20)  NOT NULL,   -- ログイン / 閲覧 / 登録 / 更新 / 削除 / 出力 / 計算
    Target    NVARCHAR(50)  NOT NULL,
    TargetKey NVARCHAR(50)  NULL,
    Detail    NVARCHAR(1000) NULL,
    Machine   NVARCHAR(100) NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_T_AuditLog_At')
CREATE INDEX IX_T_AuditLog_At ON dbo.T_AuditLog(LoggedAt);
GO

-- 操作ログは追記のみ(改ざん防止)。更新・削除はトリガーで拒否する
IF OBJECT_ID('dbo.TR_T_AuditLog_ReadOnly') IS NULL
EXEC('CREATE TRIGGER dbo.TR_T_AuditLog_ReadOnly ON dbo.T_AuditLog INSTEAD OF UPDATE, DELETE AS
BEGIN
    RAISERROR(N''操作ログは変更・削除できません。'', 16, 1);
END');
GO
