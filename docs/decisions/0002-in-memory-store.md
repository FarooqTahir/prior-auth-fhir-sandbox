# 0002: Keep requests in memory

Status: accepted

## Context

The sandbox exists so people can submit test requests, review them and inquire about them. Nobody needs those requests to survive a restart, and a database would add setup steps before the first request.

## Decision

Store requests in a `ConcurrentDictionary` keyed by request ID, with a second index from claim identifier to request ID for `$inquire`. Each request keeps its own timeline of events behind a lock.

## Consequences

- `dotnet run` is the only setup step, and the tests start a clean service each time.
- Restarting the service clears every request.
- A real implementation would store requests and their events in PostgreSQL, keep the event list append only for audit and put the request ID on every log line.
