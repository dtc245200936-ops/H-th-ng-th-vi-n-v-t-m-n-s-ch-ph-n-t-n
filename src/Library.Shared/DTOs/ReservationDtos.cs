namespace Library.Shared.DTOs;

public record CreateReservationRequest(
    Guid UserId,
    Guid BookId
);

public record ReservationResponse(
    Guid Id,
    Guid UserId,
    Guid BookId,
    string BookTitle,
    string Status,
    string? Note,
    Guid CorrelationId,
    DateTime CreatedAt,
    DateTime? UpdatedAt
);

public record UpdateReservationStatusRequest(
    string Status
);