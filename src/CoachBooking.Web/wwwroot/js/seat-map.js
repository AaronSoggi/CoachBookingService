// Interactive seat map for the journey page.
// Loads seat availability as JSON, draws the coach (rows of 4 with an aisle),
// lets the customer pick seats, and sends the choice to checkout.

(async function () {
  const container = document.getElementById("seat-map");
  if (!container) return;

  const continueButton = document.getElementById("continue-button");
  const selectedText = document.getElementById("selected-seats");
  const totalText = document.getElementById("total-price");
  const hint = document.getElementById("seat-hint");
  const ticketInputs = document.querySelectorAll("input[name='ticketType']");

  const selected = new Set();
  let map;

  try {
    // fetch only rejects on network failure, so check the status too.
    const response = await fetch(container.dataset.seatsUrl, { headers: { Accept: "application/json" } });
    if (!response.ok) throw new Error(`Status ${response.status}`);
    map = await response.json();
  } catch {
    container.innerHTML = '<p class="field-error">Sorry, the seats couldn\'t be loaded. Please refresh the page.</p>';
    return;
  }

  drawCoach();
  updateSummary();

  ticketInputs.forEach(input => input.addEventListener("change", updateSummary));
  continueButton.addEventListener("click", goToCheckout);

  function drawCoach() {
    const coach = document.createElement("div");
    coach.className = "coach";

    const front = document.createElement("div");
    front.className = "coach-front";
    front.textContent = "Front of coach";
    coach.append(front);

    // Seats arrive in order (1A, 1B, 1C, 1D, 2A …), so slice them into rows.
    for (let i = 0; i < map.seats.length; i += map.seatsPerRow) {
      const row = document.createElement("div");
      row.className = "seat-row";

      map.seats.slice(i, i + map.seatsPerRow).forEach((seat, index) => {
        // The aisle sits between B and C.
        if (index === 2) {
          const aisle = document.createElement("span");
          aisle.className = "aisle";
          aisle.textContent = Math.floor(i / map.seatsPerRow) + 1;
          row.append(aisle);
        }

        row.append(makeSeat(seat));
      });

      coach.append(row);
    }

    container.replaceChildren(coach);

    if (!map.seats.some(s => s.available)) {
      hint.textContent = "This journey can't be booked online.";
    }
  }

  function makeSeat(seat) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "seat";
    button.textContent = seat.label;
    button.disabled = !seat.available;
    button.setAttribute("aria-pressed", "false");
    button.setAttribute("aria-label", `Seat ${seat.label}${seat.available ? "" : ", taken"}`);

    button.addEventListener("click", () => toggleSeat(seat.label, button));
    return button;
  }

  function toggleSeat(label, button) {
    if (selected.has(label)) {
      selected.delete(label);
    } else {
      if (selected.size >= map.maxSeats) {
        hint.textContent = `You can choose up to ${map.maxSeats} seats.`;
        return;
      }
      selected.add(label);
    }

    const isSelected = selected.has(label);
    button.classList.toggle("selected", isSelected);
    button.setAttribute("aria-pressed", String(isSelected));
    updateSummary();
  }

  function ticketType() {
    return document.querySelector("input[name='ticketType']:checked").value;
  }

  function updateSummary() {
    if (!map) return;

    const seats = orderedSelection();
    const fare = ticketType() === "Return" ? map.returnFare : map.singleFare;
    const total = fare * seats.length;

    selectedText.textContent = seats.length ? seats.join(", ") : "None yet";
    totalText.textContent = new Intl.NumberFormat("en-GB", { style: "currency", currency: "GBP" }).format(total);
    continueButton.disabled = seats.length === 0;

    if (seats.length > 0 && seats.length < map.maxSeats) hint.textContent = "";
  }

  // Keep seats in coach order (1A, 1B, 2A) rather than click order.
  function orderedSelection() {
    return map.seats.map(s => s.label).filter(label => selected.has(label));
  }

  function goToCheckout() {
    const params = new URLSearchParams({ journeyId: map.journeyId, ticketType: ticketType() });
    orderedSelection().forEach(seat => params.append("seats", seat));
    window.location.href = `${container.dataset.checkoutUrl}?${params}`;
  }
})();
