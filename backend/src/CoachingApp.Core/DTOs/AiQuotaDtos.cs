namespace CoachingApp.Core.DTOs;

public record AiQuotaStatus(
    int Used,
    int Limit,
    int Remaining,
    DateTime PeriodStart,
    DateTime PeriodEnd
);
