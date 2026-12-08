# Contract: AI assistant (v1, rev. 2)

Owner stories: US-021, US-022. **Model provider: Azure OpenAI** (BMAD-Q14) behind the `IChatModel` port (Application layer); Infrastructure adapter holds endpoint/deployment name/API key (from Key Vault or environment, never in source); tests use a recorded fake (AC-084). Prompts carry only first name, cart/quote data and public catalog content; no email, phone, address or card data (ASSUMPTION-017). Azure OpenAI content filtering stays enabled; tenant/region/data terms: O-12.

## Endpoints
| Method | Path | Notes |
|---|---|---|
| POST | `/assistant/sessions` | creates session (auth required; anonymous browsing chat out of scope) |
| POST | `/assistant/sessions/{id}/messages` | `{ text }` -> streamed `{ reply, cards:[designOrPlan], cartChanges:[], checkoutLink? , handoff? }` |
| GET | `/assistant/sessions/{id}` | redacted history |

## Tool layer (server side only; the model never calls storage directly)
Allowed tools: `searchDesigns`, `getAvailability`, `quote` (= pricing quote), `listOffers`, `getLoyalty`, `addCartLine`, `updateCartLine`, `removeCartLine` (only when preceded by an explicit customer instruction in the same turn, enforced by the tool layer), `getCart`, `createCheckoutLink` (returns link to secure checkout; does not create an order), `createHandoff`.
Forbidden: any payment/charge/order-create/refund/price-change tool.
Guardrails: card-number pattern (Luhn) and CVC detection on input -> redact before storage/model, respond with refusal to accept card data; system prompt never asks for card details; prompt-injection text from catalog/user treated as data; output moderation; token/cost budget per session; rate limits.
Handoff: `POST /assistant/handoffs` `{ sessionId, reason: CUSTOM_QUOTE|PAYMENT_ISSUE|UNRESOLVED, summary }` -> staff queue item routed to the customer's serving location (Central Admin queue if none) (admin contract); customer told expected response time (config).

## Consistency rule
Every price, discount, availability and loyalty statement originates from the same services as the storefront (ADR-002/ADR-004); tests assert equality for identical carts (AC-027).

## Observability
Per message: latency, tool calls, handoff rate, refusal count; no raw PII in logs.
