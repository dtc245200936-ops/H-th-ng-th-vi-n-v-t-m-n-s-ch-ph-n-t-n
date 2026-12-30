using Library.Shared.Data;
using Library.Shared.DTOs;
using Library.Shared.Entities;
using Library.Shared.Enums;
using Library.Shared.Events;
using Library.API.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<LibraryDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryDbContext>();
    db.Database.EnsureCreated();
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "Library.API" }));

// Chức năng 1 & 2: Tra cứu danh sách sách (hỗ trợ lọc ?availableOnly=true) kèm trạng thái khả dụng
app.MapGet("/books", async (bool? availableOnly, LibraryDbContext db, ILogger<Program> logger) =>
{
    logger.LogInformation("Fetching books (availableOnly: {AvailableOnly})", availableOnly);

    var query = db.Books.AsNoTracking();
    if (availableOnly == true)
    {
        query = query.Where(b => b.AvailableCopies > 0);
    }

    var books = await query
        .Select(b => new BookDetailDto(
            b.Id,
            b.Title,
            b.Author,
            b.ISBN,
            b.TotalCopies,
            b.AvailableCopies,
            b.TotalCopies - b.AvailableCopies,
            b.AvailableCopies > 0,
            b.AvailableCopies > 0 ? $"Con {b.AvailableCopies} ban kha dung" : "Het sach"
        ))
        .ToListAsync();

    return Results.Ok(books);
});

// Chức năng 1: Tra cứu chi tiết sách kèm thông tin số bản khả dụng
app.MapGet("/books/{id:guid}", async (Guid id, LibraryDbContext db, ILogger<Program> logger) =>
{
    logger.LogInformation("Fetching book details for BookId: {BookId}", id);
    var book = await db.Books.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
    if (book is null)
        return Results.NotFound(new { message = "Khong tim thay sach" });

    var result = new BookDetailDto(
        book.Id,
        book.Title,
        book.Author,
        book.ISBN,
        book.TotalCopies,
        book.AvailableCopies,
        book.TotalCopies - book.AvailableCopies,
        book.AvailableCopies > 0,
        book.AvailableCopies > 0 ? $"Con {book.AvailableCopies} ban kha dung" : "Het sach"
    );

    return Results.Ok(result);
});

// Chức năng 2: Tra cứu nhanh số bản đang khả dụng của một đầu sách
app.MapGet("/books/{id:guid}/availability", async (Guid id, LibraryDbContext db, ILogger<Program> logger) =>
{
    logger.LogInformation("Checking available copies for BookId: {BookId}", id);
    var book = await db.Books.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
    if (book is null)
        return Results.NotFound(new { message = "Khong tim thay sach" });

    var response = new BookAvailabilityResponse(
        book.Id,
        book.Title,
        book.TotalCopies,
        book.AvailableCopies,
        book.TotalCopies - book.AvailableCopies,
        book.AvailableCopies > 0,
        book.AvailableCopies > 0
            ? $"San sang dat muon ({book.AvailableCopies}/{book.TotalCopies} ban kha dung)"
            : "Tam het sach (0 ban kha dung)"
    );

    return Results.Ok(response);
});

// Chức năng 3: Gửi yêu cầu đặt mượn sách (lưu trạng thái Pending chờ xử lý bất đồng bộ)
app.MapPost("/reservations", async (
    CreateReservationRequest request,
    LibraryDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    var correlationId = Guid.NewGuid();
    logger.LogInformation("[CorrelationId: {CorrelationId}] Received reservation request from UserId: {UserId} for BookId: {BookId}",
        correlationId, request.UserId, request.BookId);

    var userExists = await db.Users.AnyAsync(u => u.Id == request.UserId, cancellationToken);
    if (!userExists)
        return Results.BadRequest(new { message = "Nguoi dung khong ton tai" });

    var book = await db.Books.FirstOrDefaultAsync(b => b.Id == request.BookId, cancellationToken);
    if (book is null)
        return Results.NotFound(new { message = "Khong tim thay sach" });

    var hasActiveReservation = await db.Reservations.AnyAsync(r =>
        r.UserId == request.UserId &&
        r.BookId == request.BookId &&
        (r.Status == ReservationStatus.Pending ||
         r.Status == ReservationStatus.Reserved ||
        r.Status == ReservationStatus.Borrowed),
        cancellationToken);

    if (hasActiveReservation)
        return Results.Conflict(new { message = "Ban da co yeu cau dat hoac dang muon cuon sach nay" });

    var reservation = new Reservation
    {
        Id = Guid.NewGuid(),
        UserId = request.UserId,
        BookId = request.BookId,
        Status = ReservationStatus.Pending,
        Note = "Yeu cau da duoc tiep nhan, dang cho xu ly",
        CorrelationId = correlationId,
        CreatedAt = DateTime.UtcNow
    };

    db.Reservations.Add(reservation);
    await db.SaveChangesAsync(cancellationToken);

    logger.LogInformation("[CorrelationId: {CorrelationId}] Saved Reservation {ReservationId} with status Pending",
        correlationId, reservation.Id);

    await publisher.PublishReservationCreatedAsync(new ReservationCreatedEvent(
        reservation.Id,
        reservation.BookId,
        reservation.UserId,
        reservation.CreatedAt,
        reservation.CorrelationId.ToString()),
        cancellationToken);

    var response = new ReservationResponse(
        reservation.Id,
        reservation.UserId,
        reservation.BookId,
        book.Title,
        reservation.Status.ToString(),
        reservation.Note,
        reservation.CorrelationId,
        reservation.CreatedAt,
        reservation.UpdatedAt
    );

    return Results.Accepted($"/reservations/{reservation.Id}", response);
});

app.MapGet("/reservations/{id:guid}", async (Guid id, LibraryDbContext db) =>
{
    var reservation = await db.Reservations
        .AsNoTracking()
        .Include(r => r.Book)
        .FirstOrDefaultAsync(r => r.Id == id);

    if (reservation is null)
        return Results.NotFound(new { message = "Khong tim thay yeu cau dat muon" });

    if (reservation.Book is null)
        return Results.NotFound(new { message = "Khong tim thay sach cua yeu cau dat muon" });

    return Results.Ok(ToReservationResponse(reservation, reservation.Book.Title));
});

app.MapGet("/users/{userId:guid}/reservations", async (
    Guid userId,
    bool? activeOnly,
    LibraryDbContext db) =>
{
    var userExists = await db.Users.AnyAsync(u => u.Id == userId);
    if (!userExists)
        return Results.NotFound(new { message = "Nguoi dung khong ton tai" });

    IQueryable<Reservation> query = db.Reservations
        .AsNoTracking()
        .Where(r => r.UserId == userId)
        .Include(r => r.Book);

    if (activeOnly == true)
    {
        query = query.Where(r =>
            r.Status == ReservationStatus.Reserved ||
            r.Status == ReservationStatus.Borrowed);
    }

    var reservations = await query
        .OrderByDescending(r => r.CreatedAt)
        .ToListAsync();

    var responses = reservations
        .Where(r => r.Book is not null)
        .Select(r => ToReservationResponse(r, r.Book!.Title))
        .ToList();

    return Results.Ok(responses);
});

// Chức năng 6: Cập nhật trạng thái đặt mượn theo vòng đời xử lý
app.MapPatch("/reservations/{id:guid}/status",
    async (Guid id, UpdateReservationStatusRequest request, LibraryDbContext db, ILogger<Program> logger) =>
{
    if (!Enum.TryParse<ReservationStatus>(request.Status, ignoreCase: true, out var nextStatus) ||
        !Enum.IsDefined(nextStatus))
    {
        return Results.BadRequest(new
        {
            message = "Trang thai khong hop le. Chi ho tro Pending, Reserved, Rejected, Borrowed, Returned"
        });
    }

    await using var transaction = await db.Database.BeginTransactionAsync();

    var reservation = await db.Reservations
        .FirstOrDefaultAsync(r => r.Id == id);

    if (reservation is null)
        return Results.NotFound(new { message = "Khong tim thay yeu cau dat muon" });

    var book = await db.Books
        .FirstOrDefaultAsync(b => b.Id == reservation.BookId);

    if (book is null)
        return Results.NotFound(new { message = "Khong tim thay sach cua yeu cau dat muon" });

    if (reservation.Status == nextStatus)
    {
        await transaction.CommitAsync();
        return Results.Ok(ToReservationResponse(reservation, book.Title));
    }

    var isValidTransition = reservation.Status switch
    {
        ReservationStatus.Pending => nextStatus is ReservationStatus.Reserved or ReservationStatus.Rejected,
        ReservationStatus.Reserved => nextStatus == ReservationStatus.Borrowed,
        ReservationStatus.Borrowed => nextStatus == ReservationStatus.Returned,
        _ => false
    };

    if (!isValidTransition)
    {
        return Results.BadRequest(new
        {
            message = $"Khong the chuyen trang thai tu {reservation.Status} sang {nextStatus}"
        });
    }

    if (nextStatus == ReservationStatus.Reserved)
    {
        if (book.AvailableCopies <= 0)
            return Results.Conflict(new { message = "Sach da het ban kha dung" });

        book.AvailableCopies -= 1;
    }
    else if (nextStatus == ReservationStatus.Returned)
    {
        book.AvailableCopies += 1;
    }

    reservation.Status = nextStatus;
    reservation.Note = nextStatus switch
    {
        ReservationStatus.Reserved => "Dat muon thanh cong",
        ReservationStatus.Rejected => "Tu choi: Sach da het ban kha dung",
        ReservationStatus.Borrowed => "Da cho muon sach",
        ReservationStatus.Returned => "Da tra sach",
        _ => reservation.Note
    };
    reservation.UpdatedAt = DateTime.UtcNow;

    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    logger.LogInformation(
        "[CorrelationId: {CorrelationId}] Reservation {ReservationId} -> {Status}",
        reservation.CorrelationId,
        reservation.Id,
        reservation.Status);

    return Results.Ok(ToReservationResponse(reservation, book.Title));
});

app.Run();

static ReservationResponse ToReservationResponse(Reservation reservation, string bookTitle)
{
    return new ReservationResponse(
        reservation.Id,
        reservation.UserId,
        reservation.BookId,
        bookTitle,
        reservation.Status.ToString(),
        reservation.Note,
        reservation.CorrelationId,
        reservation.CreatedAt,
        reservation.UpdatedAt
    );
}