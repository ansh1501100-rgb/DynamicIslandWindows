# Architecture

## Runtime flow

Platform adapters emit normalized events -> ActivityManager owns activity lifecycle -> priority selection chooses a primary activity -> presentation controller maps activity state to compact/minimal/expanded layout -> WinUI/Composition renders the capsule.

## Layer rules

- Platform adapters must not reference UI types.
- Activity models must not contain WinUI controls or dispatcher objects.
- The activity manager owns lifecycle and priority ordering.
- UI observes immutable snapshots/events and renders them on the UI dispatcher.
- Activity-specific views must not create their own overlay windows.

## Activity lifecycle

Created -> Pending -> Active -> Suspended / Stale -> Completed -> Dismissed.

Presentation is independent: Hidden, Compact, Minimal, Expanded. A playing music activity can remain Active while its presentation changes from Compact to Expanded.

## Priority policy

Priority is a product policy, not an operating-system fact. User interaction should pin the expanded activity temporarily. Critical user-facing events can outrank passive telemetry. System monitoring should remain low priority and should not repeatedly interrupt the Island.

## Privacy and permissions

Notification contents and cross-application data should be accessed only through supported Windows APIs and explicit user consent. Do not scrape private application databases, inject into other processes, or bypass app permission boundaries.
