namespace Emprendemos.Domain;

public sealed record LoginRequest(string Username, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record CreatePartyRequest(
    string PartyType,
    string DisplayName,
    string? IdentificationType,
    string? IdentificationNumber,
    string? PrimaryPhone,
    string? PrimaryEmail,
    string? NotificationAddress,
    string? City,
    string? Department,
    string? Country,
    string? Occupation,
    string? LegalRepresentativeName,
    string? Observations,
    string? PrivacyAuthorizationStatus);

public sealed record UpdatePartyRequest(
    string DisplayName,
    string? PrimaryPhone,
    string? PrimaryEmail,
    string? NotificationAddress,
    string? City,
    string? Department,
    string? Country,
    string? Occupation,
    string? LegalRepresentativeName,
    string? Observations,
    string? PrivacyAuthorizationStatus);

public sealed record ArchiveRequest(string Reason);

public sealed record CreatePropertyRequest(
    string PropertyType,
    string Name,
    string Address,
    string City,
    string? Department,
    string? RealEstateRegistration,
    string? CadastralReference,
    string? LegalNotes);

public sealed record UpdatePropertyRequest(
    string PropertyType,
    string Name,
    string Address,
    string City,
    string Department,
    string? RealEstateRegistration,
    string? CadastralReference,
    string? LegalNotes,
    string Status);

public sealed record CreatePropertyUnitRequest(
    string UnitType,
    string UnitNumber,
    string? Floor,
    int? Bedrooms,
    decimal? Bathrooms,
    decimal? AreaSqm,
    string? Notes);

public sealed record UpdatePropertyUnitRequest(
    string UnitType,
    string UnitNumber,
    string? Floor,
    int? Bedrooms,
    decimal? Bathrooms,
    decimal? AreaSqm,
    string Status,
    string? Notes);

public sealed record AddOwnershipRequest(
    Guid PartyId,
    decimal OwnershipPercentage,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    bool IsPaymentRecipient,
    string? Notes);

public sealed record CreateContractRequest(
    string? ContractNumber,
    string ContractType,
    Guid PropertyUnitId,
    string? ContractPlace,
    DateOnly? SignedDate,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Status,
    string? DestinationType,
    decimal RentAmount,
    int PaymentDay,
    string? PaymentTiming,
    string? PaymentInstructions,
    decimal? AdministrationFee,
    decimal? SecurityDeposit,
    int? NoticeMonths,
    DateOnly? NextIncreaseDate,
    string? Notes);

public sealed record UpdateContractRequest(
    string ContractType,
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
    string? Notes);

public sealed record AddLeasePartyRequest(Guid PartyId, string PartyRole, bool IsPrimary, string? Notes);
public sealed record UpsertCommissionRuleRequest(string CalculationType, decimal? Percentage, decimal? FixedAmount, string? CalculationBase, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? Notes);
public sealed record UpsertLateInterestRuleRequest(string? FormulaType, decimal? AnnualRate, int GraceDays, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? SourceNotes, bool RequiresManualConfirmation);
public sealed record AddPenaltyRuleRequest(string PenaltyType, string CalculationType, decimal Value, string? ApplicationCondition, bool RequiresManualConfirmation);
public sealed record ChangeStatusRequest(string Status, string Reason);

public sealed record CreateChargeRequest(Guid LeaseContractId, string Concept, string Description, decimal Amount, DateOnly DueDate, DateOnly? PeriodStart, DateOnly? PeriodEnd);
public sealed record CreatePaymentRequest(Guid? LeaseContractId, decimal Amount, DateOnly PaymentDate, string? Reference, string? PaymentMethod, string? Observations);
public sealed record AllocatePaymentRequest(Guid ChargeId, decimal Amount);
public sealed record ReverseRequest(string Reason);

public sealed record CreateMaintenanceRequest(Guid PropertyUnitId, Guid? LeaseContractId, string Title, string Description, string? Priority, string? EconomicResponsibility, decimal? EstimatedCost, string? Notes);
public sealed record UpdateMaintenanceRequest(string Title, string Description, string Priority, string Status, string EconomicResponsibility, decimal? EstimatedCost, decimal? ActualCost, DateOnly? CompletedDate, string? Notes);
public sealed record SetAccountActiveRequest(bool IsActive, string Reason);

public sealed record CreateHandoverInspectionRequest(
    Guid LeaseContractId,
    string InspectionType,
    DateOnly InspectionDate,
    string? MeterNotes,
    string? GeneralNotes);

public sealed record UpdateHandoverInspectionRequest(
    string InspectionType,
    DateOnly InspectionDate,
    string? MeterNotes,
    string? GeneralNotes);

public sealed record CreateInventoryItemRequest(
    string AreaName,
    string ItemName,
    decimal Quantity,
    string ConditionStatus,
    string? Description,
    string? Observations,
    int SortOrder);

public sealed record UpdateInventoryItemRequest(
    string AreaName,
    string ItemName,
    decimal Quantity,
    string ConditionStatus,
    string? Description,
    string? Observations,
    int SortOrder);
