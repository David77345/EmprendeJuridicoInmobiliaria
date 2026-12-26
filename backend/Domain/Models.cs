namespace Emprendemos.Domain;

public sealed record UserAccount(
    Guid Id,
    string Username,
    string DisplayName,
    string PasswordHash,
    string AccountType,
    bool IsActive,
    bool MustChangePassword,
    int FailedLoginCount,
    DateTime? LockoutEndAt,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record PartyListItem(
    Guid Id,
    string PartyType,
    string DisplayName,
    string? IdentificationType,
    string? IdentificationNumber,
    string? PrimaryPhone,
    string? PrimaryEmail,
    string Status,
    DateTime CreatedAt);

public sealed record PartyDetail(
    Guid Id,
    string PartyType,
    string DisplayName,
    string? FullName,
    string? IdentificationType,
    string? IdentificationNumber,
    string? LegalName,
    string? TaxIdentificationNumber,
    string? LegalRepresentativeName,
    string? PrimaryPhone,
    string? PrimaryEmail,
    string? NotificationAddress,
    string? City,
    string? Department,
    string Country,
    string? Occupation,
    string? Observations,
    string PrivacyAuthorizationStatus,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record PropertyListItem(
    Guid Id,
    string PropertyType,
    string Name,
    string Address,
    string City,
    string Department,
    string Status,
    int UnitCount,
    DateTime CreatedAt);

public sealed record PropertyUnitListItem(
    Guid Id,
    Guid PropertyId,
    string UnitType,
    string UnitNumber,
    string? Floor,
    int? Bedrooms,
    decimal? Bathrooms,
    decimal? AreaSqm,
    string Status,
    string? Notes);

public sealed record OwnershipItem(
    Guid Id,
    Guid PropertyId,
    Guid PartyId,
    string OwnerName,
    decimal OwnershipPercentage,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    bool IsPaymentRecipient,
    string? Notes);

public sealed record PropertyDetail(
    Guid Id,
    string PropertyType,
    string Name,
    string Address,
    string City,
    string Department,
    string Country,
    string? RealEstateRegistration,
    string? CadastralReference,
    string? LegalNotes,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<PropertyUnitListItem> Units,
    IReadOnlyList<OwnershipItem> Owners);

public sealed record ContractListItem(
    Guid Id,
    string ContractNumber,
    string ContractType,
    Guid PropertyUnitId,
    string PropertyLabel,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    decimal RentAmount,
    int PaymentDay,
    decimal OutstandingBalance,
    DateTime CreatedAt);

public sealed record LeasePartyItem(
    Guid Id,
    Guid PartyId,
    string PartyName,
    string PartyRole,
    bool IsPrimary,
    string? Notes);

public sealed record ContractDetail(
    Guid Id,
    string ContractNumber,
    string ContractType,
    Guid PropertyUnitId,
    string PropertyLabel,
    string? ContractPlace,
    DateOnly? SignedDate,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    string DestinationType,
    decimal RentAmount,
    int PaymentDay,
    string PaymentTiming,
    string? PaymentInstructions,
    decimal? AdministrationFee,
    decimal? SecurityDeposit,
    int? NoticeMonths,
    DateOnly? NextIncreaseDate,
    string? Notes,
    IReadOnlyList<LeasePartyItem> Parties,
    CommissionRuleItem? CommissionRule,
    LateInterestRuleItem? LateInterestRule,
    IReadOnlyList<PenaltyRuleItem> PenaltyRules);

public sealed record CommissionRuleItem(
    Guid Id,
    string CalculationType,
    decimal? Percentage,
    decimal? FixedAmount,
    string CalculationBase,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? Notes);

public sealed record LateInterestRuleItem(
    Guid Id,
    string FormulaType,
    decimal? AnnualRate,
    int GraceDays,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? SourceNotes,
    bool RequiresManualConfirmation);

public sealed record PenaltyRuleItem(
    Guid Id,
    string PenaltyType,
    string CalculationType,
    decimal Value,
    string? ApplicationCondition,
    bool RequiresManualConfirmation);

public sealed record ChargeItem(
    Guid Id,
    Guid LeaseContractId,
    string ContractNumber,
    string Concept,
    string Description,
    decimal Amount,
    decimal AllocatedAmount,
    decimal OutstandingBalance,
    DateOnly DueDate,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    string Status,
    DateTime CreatedAt);

public sealed record PaymentItem(
    Guid Id,
    Guid? LeaseContractId,
    string? ContractNumber,
    decimal Amount,
    decimal AllocatedAmount,
    decimal AvailableAmount,
    DateOnly PaymentDate,
    string? Reference,
    string PaymentMethod,
    string Status,
    string? Observations,
    DateTime CreatedAt);

public sealed record AllocationItem(
    Guid Id,
    Guid PaymentId,
    Guid ChargeId,
    decimal Amount,
    DateTime CreatedAt);

public sealed record StatementSummary(
    Guid LeaseContractId,
    string ContractNumber,
    decimal TotalCharges,
    decimal TotalPayments,
    decimal TotalAllocated,
    decimal OutstandingBalance,
    decimal CreditBalance,
    IReadOnlyList<ChargeItem> Charges,
    IReadOnlyList<PaymentItem> Payments);

public sealed record DocumentListItem(
    Guid Id,
    string Title,
    string DocumentType,
    string Confidentiality,
    string Status,
    int VersionCount,
    DateTime CreatedAt);

public sealed record DocumentVersionItem(
    Guid Id,
    Guid DocumentId,
    int VersionNumber,
    string OriginalFileName,
    string StoredFileName,
    string StoragePath,
    string Extension,
    string MimeType,
    long SizeBytes,
    string Sha256Hash,
    string VersionStatus,
    string? Observations,
    DateTime CreatedAt);

public sealed record MaintenanceItem(
    Guid Id,
    Guid PropertyUnitId,
    Guid? LeaseContractId,
    string PropertyLabel,
    string Title,
    string Description,
    string Priority,
    string Status,
    string EconomicResponsibility,
    decimal? EstimatedCost,
    decimal? ActualCost,
    DateOnly ReportedDate,
    DateOnly? CompletedDate,
    string? Notes,
    DateTime CreatedAt);

public sealed record AuditItem(
    Guid Id,
    string? Username,
    string Action,
    string? EntityType,
    Guid? EntityId,
    string Outcome,
    string? Reason,
    string? Details,
    string? IpAddress,
    DateTime CreatedAt);

public sealed record DashboardSummary(
    int ActiveParties,
    int ActiveProperties,
    int AvailableUnits,
    int ActiveContracts,
    int ExpiringContracts,
    int OverdueCharges,
    decimal OutstandingBalance,
    int OpenMaintenance,
    int Documents);

public sealed record AccountSummary(
    Guid Id,
    string Username,
    string DisplayName,
    string AccountType,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record HandoverInspectionListItem(
    Guid Id,
    Guid LeaseContractId,
    string ContractNumber,
    string PropertyLabel,
    string InspectionType,
    DateOnly InspectionDate,
    string Status,
    int ItemCount,
    string? MeterNotes,
    string? GeneralNotes,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record InventoryItemRecord(
    Guid Id,
    Guid HandoverInspectionId,
    string AreaName,
    string ItemName,
    decimal Quantity,
    string ConditionStatus,
    string? Description,
    string? Observations,
    int SortOrder,
    DateTime CreatedAt,
    DateTime UpdatedAt);
