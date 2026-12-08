# Contract: assistant (v2)
Owner stories: US-025, US-026. Azure OpenAI behind `IChatModel`; the model reaches the platform only through server-side tools (ADR-004).

| Method | Path | Notes |
|---|---|---|
| POST | `/assistant/sessions` | signed-in customers only |
| POST | `/assistant/sessions/{id}/messages` | `{text}` -> streamed reply with optional `suggestion` |
| POST | `/assistant/sessions/{id}/handoff` | creates a staff hand-off for the relevant location |

Tools (allow-list): `search_packages(collection, scope, budget, roomCount)`, `get_package(id)`, `price_package(selection)` (calls the pricing engine), `edit_cart_selection(lineId, change)` (same validation as the cart: parts, rooms >= N, tier, add-ons), `check_availability(homeId)`. Not available: payment, order creation, refund, price override. A selection built by the assistant must price identically to the storefront (AC-082). Card-number patterns are redacted before the model call and in stored transcripts (AC-084). Checkout is always a link to the normal checkout (AC-083).
