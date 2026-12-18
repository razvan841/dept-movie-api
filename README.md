# dept-movie-api

A small website for searching movie information, built for the DEPT® backend case.

**Stack:** ASP.NET Core (.NET 10), PostgreSQL, Redis, plain JavaScript with Tailwind.
Movie data will come from [TMDB](https://www.themoviedb.org/).

**Status:** project setup is done. Login and movie search are not built yet.

## Run it

You need Docker.

1. Copy `.env.example` to `.env` and set `POSTGRES_PASSWORD`. The other two values are not used yet.
2. Run `docker compose up --build`.
3. Open http://localhost:8080/health. It should report `Healthy`.

### Run the tests

This needs the .NET 10 SDK.

```
dotnet test
```

## Decisions

| Decision | Why |
|---|---|
| TMDB as the movie API | It is free for non-commercial use, and one search call returns title, release date, plot and genres. IMDb's own API is a paid product. |
| One API project and one test project | The app is small. More layers would add files without making it easier to follow. |
| Redis is optional at runtime, PostgreSQL is not | Redis only holds cached data, so losing it should make the app slower, not break it. `/health` reports `Degraded` without Redis and `Unhealthy` without PostgreSQL. |
| Redis calls give up after 1 second | The client waits 5 seconds by default, which is slower than skipping the cache and asking TMDB directly. |
| Secrets come from `.env` | Git ignores that file, so they are never committed. The app refuses to start if a connection string is missing. |
| PostgreSQL and Redis only listen on `127.0.0.1` | You can open them with a database viewer on your own machine, but they are not reachable from the network. |
