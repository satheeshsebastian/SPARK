# Release notes

Customers: seasonal package browse and personalized home, plan builder, cart, checkout with hosted payment, pay in
full or installments with opt-in auto-renew consent, gifts, loyalty, orders and change/cancellation requests, AI
assistant with guardrails (never takes card data, never places orders, hands off to staff).
Staff: package/item/season/tier/pricing/discount management, operations, reports, roles, staff management,
change-request review, assistant hand-off queue, past-due installments queue.

Known limitations: payment provider, Azure OpenAI and email are simulated/fake in tests and default config; installment
charges run via a Central-Admin endpoint (no hosted scheduler); installment remainder cents differ from US-021/022
allocation by up to n-1 cents; auto-renew records consent only.
