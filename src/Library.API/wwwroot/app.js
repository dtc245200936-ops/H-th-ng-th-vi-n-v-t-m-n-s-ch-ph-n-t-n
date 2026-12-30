const booksElement = document.querySelector("#books");
const availableOnly = document.querySelector("#availableOnly");
const reservationResult = document.querySelector("#reservationResult");
const reservationLookupResult = document.querySelector("#reservationLookupResult");
const statusResult = document.querySelector("#statusResult");
const userReservationsResult = document.querySelector("#userReservationsResult");

async function api(path, options = {}) {
  const response = await fetch(path, options);
  const contentType = response.headers.get("content-type") ?? "";
  const data = contentType.includes("application/json")
    ? await response.json()
    : await response.text();

  if (!response.ok) {
    throw new Error(data.message ?? data ?? `Lỗi HTTP ${response.status}`);
  }

  return data;
}

function showToast(message) {
  const toast = document.querySelector("#toast");
  toast.textContent = message;
  toast.classList.add("show");
  setTimeout(() => toast.classList.remove("show"), 2200);
}

async function loadHealth() {
  const health = document.querySelector("#health");
  try {
    const result = await api("/health");
    health.textContent = `API: ${result.status}`;
  } catch {
    health.textContent = "API không phản hồi";
  }
}

async function loadBooks() {
  booksElement.innerHTML = '<div class="empty">Đang tải danh sách sách...</div>';

  try {
    const query = availableOnly.checked ? "?availableOnly=true" : "";
    const books = await api(`/books${query}`);

    if (books.length === 0) {
      booksElement.innerHTML = '<div class="empty">Không có sách phù hợp.</div>';
      return;
    }

    booksElement.innerHTML = books.map(book => `
      <article class="book-card">
        <h3>${escapeHtml(book.title)}</h3>
        <p>Tác giả: ${escapeHtml(book.author)}</p>
        <p>ISBN: ${escapeHtml(book.isbn)}</p>
        <p class="book-id">Book ID: <code>${escapeHtml(book.id)}</code></p>
        <p class="${book.availableCopies > 0 ? "availability" : "availability unavailable"}">
          ${book.availableCopies}/${book.totalCopies} bản khả dụng
        </p>
        <button type="button" data-book-id="${book.id}">
          Xem chi tiết & tồn kho
        </button>
      </article>
    `).join("");

    booksElement.querySelectorAll("[data-book-id]").forEach(button => {
      button.addEventListener("click", () => showBookDetails(button.dataset.bookId));
    });
  } catch (error) {
    booksElement.innerHTML = `<div class="empty">Không tải được sách: ${escapeHtml(error.message)}</div>`;
  }
}

async function showBookDetails(bookId) {
  try {
    const [book, availability] = await Promise.all([
      api(`/books/${bookId}`),
      api(`/books/${bookId}/availability`)
    ]);

    showToast(
      `${book.title} | Book ID: ${bookId} | ${availability.availableCopies}/${availability.totalCopies} bản khả dụng`
    );
    document.querySelector("#bookId").value = bookId;
  } catch (error) {
    showToast(error.message);
  }
}

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#039;");
}

document.querySelector("#reservationForm").addEventListener("submit", async event => {
  event.preventDefault();
  reservationResult.textContent = "Đang gửi yêu cầu...";

  try {
    const result = await api("/reservations", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        userId: document.querySelector("#userId").value,
        bookId: document.querySelector("#bookId").value
      })
    });

    reservationResult.textContent = `Đã tạo yêu cầu ${result.id} - trạng thái ${result.status}`;
    document.querySelector("#reservationId").value = result.id;
    showToast("Đã tạo yêu cầu đặt mượn");
  } catch (error) {
    reservationResult.textContent = error.message;
  }
});

document.querySelector("#reservationLookupForm").addEventListener("submit", async event => {
  event.preventDefault();
  reservationLookupResult.textContent = "Dang tra cuu...";

  try {
    const id = document.querySelector("#lookupReservationId").value.trim();
    const result = await api(`/reservations/${encodeURIComponent(id)}`);
    const updatedAt = result.updatedAt
      ? new Date(result.updatedAt).toLocaleString("vi-VN")
      : "Chua cap nhat";

    reservationLookupResult.innerHTML = `
      <strong>Yeu cau ${escapeHtml(result.id)}</strong><br>
      Sach: ${escapeHtml(result.bookTitle)}<br>
      Trang thai: ${escapeHtml(result.status)}<br>
      Ghi chu: ${escapeHtml(result.note ?? "Khong co")}<br>
      Tao luc: ${new Date(result.createdAt).toLocaleString("vi-VN")}<br>
      Cap nhat luc: ${escapeHtml(updatedAt)}
    `;
    document.querySelector("#reservationId").value = result.id;
    showToast(`Trang thai: ${result.status}`);
  } catch (error) {
    reservationLookupResult.textContent = error.message;
  }
});

document.querySelector("#statusForm").addEventListener("submit", async event => {
  event.preventDefault();
  statusResult.textContent = "Đang cập nhật...";

  try {
    const id = document.querySelector("#reservationId").value;
    const status = document.querySelector("#status").value;
    const result = await api(`/reservations/${id}/status`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ status })
    });

    statusResult.textContent = `Yêu cầu ${result.id}: ${result.status}`;
    showToast(`Đã cập nhật: ${result.status}`);
  } catch (error) {
    statusResult.textContent = error.message;
  }
});

document.querySelector("#userReservationsForm").addEventListener("submit", async event => {
  event.preventDefault();
  userReservationsResult.textContent = "Đang tra cứu...";

  try {
    const userId = document.querySelector("#userReservationsUserId").value.trim();
    const activeOnly = document.querySelector("#activeReservationsOnly").checked;
    const reservations = await api(
      `/users/${encodeURIComponent(userId)}/reservations?activeOnly=${activeOnly}`
    );

    if (reservations.length === 0) {
      userReservationsResult.textContent = "Người dùng chưa có yêu cầu phù hợp.";
      return;
    }

    userReservationsResult.innerHTML = reservations.map(reservation => `
      <div class="reservation-item">
        <strong>${escapeHtml(reservation.bookTitle)}</strong><br>
        Trạng thái: ${escapeHtml(reservation.status)} ·
        Reservation ID: ${escapeHtml(reservation.id)}<br>
        Cập nhật: ${reservation.updatedAt
          ? new Date(reservation.updatedAt).toLocaleString("vi-VN")
          : "Chưa cập nhật"}
      </div>
    `).join("");
  } catch (error) {
    userReservationsResult.textContent = error.message;
  }
});

document.querySelector("#refreshBooks").addEventListener("click", loadBooks);
availableOnly.addEventListener("change", loadBooks);

loadHealth();
loadBooks();
