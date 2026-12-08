# 0003. Takeaway pickup slots shared by every basket

Date: 8 Dec 2026 · Status: accepted (lot 5), to confirm by Valérian

## Context

The spec lists "créneaux de retrait" as a field of each basket (section 5.1), and the mockup (`design/Panier.dc.html`) shows one pickup day and slot per order, with full slots struck through. One order can hold several products, so pickup slots per product would force the visitor to reconcile different lists.

## Decision

- One `retrait` block in `horaires.json`: pickup weekdays, first pickup, end, slot length, orders per slot. Exceptional closures apply to pickups too.
- Each product keeps its own notice (`delai_commande_h`). An order's deadline is the slot start minus the longest notice of its products, computed in Europe/Paris and checked by the server (409 after it).
- Capacity counts orders per slot (counter `retrait:{date}:{HH:mm}`), not products.

## Consequences

- The merchant sets pickups in one place (Pages CMS → Horaires et fermetures → Retrait des paniers à emporter).
- A product that needs different pickup days (a Sunday-only cake, say) isn't possible yet. It would take an optional per-product list of weekdays that narrows the shared slots.
- An unpaid order holds its place until Stripe expires the Checkout session (30 minutes), then the `checkout.session.expired` webhook releases it.
