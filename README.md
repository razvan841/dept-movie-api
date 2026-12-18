# dept-movie-api

A small website for searching movie information, built for the DEPT® backend case.

**Stack:** ASP.NET Core (.NET 10), PostgreSQL, Redis, plain JavaScript with Tailwind.
Movie data will come from [TMDB](https://www.themoviedb.org/).

**Status:** register and login work through the API. Movie search and the web page are not built yet.

## Run it

You need Docker.

1. Copy `.env.example` to `.env` and fill it in:
   - `POSTGRES_PASSWORD`: anything you like, letters and digits only.
   - `Jwt__SigningKey`: at least 32 characters. `openssl rand -base64 48` generates a good one.
   - `Tmdb__AccessToken`: not used yet.
2. Run `docker compose up --build`.
3. Open http://localhost:8080/health. It should report `Healthy`.

The tables and a demo account are created on startup. On the very first start, the log shows one failed
query on `__EFMigrationsHistory`. That is expected: it is how Entity Framework finds out the database is empty.

**Demo account:** username `demo`, password `demo-movies`.

### Run the tests

This needs the .NET 10 SDK, and Docker for a temporary PostgreSQL.

```
dotnet test
```

## API

| Endpoint | Login needed | What it does |
|---|---|---|
| `POST /api/auth/register` | No | Creates an account and returns a token |
| `POST /api/auth/login` | No | Returns a token |
| `GET /api/me` | Yes | Returns the logged-in user |
| `GET /health` | No | Reports whether PostgreSQL and Redis are reachable |

Register and login take `{"userName": "...", "password": "..."}`.
Send the token with other requests as `Authorization: Bearer <token>`.

## Decisions

| Decision | Why |
|---|---|
| TMDB as the movie API | It is free for non-commercial use, and one search call returns title, release date, plot and genres. IMDb's own API is a paid product. |
| One API project and one test project | The app is small. More layers would add files without making it easier to follow. |
| Redis is optional at runtime, PostgreSQL is not | Redis only holds cached data, so losing it should make the app slower, not break it. `/health` reports `Degraded` without Redis and `Unhealthy` without PostgreSQL. |
| Redis calls give up after 1 second | The client waits 5 seconds by default, which is slower than skipping the cache and asking TMDB directly. |
| Secrets come from `.env` | Git ignores that file, so they are never committed. The app refuses to start if one it needs is missing. |
| PostgreSQL and Redis only listen on `127.0.0.1` | You can open them with a database viewer on your own machine, but they are not reachable from the network. |
| A small `Users` table instead of ASP.NET Core Identity | Identity adds four tables, mostly for features this app does not have. Only its password hasher is used, because hashing is easy to get wrong. |
| Usernames are stored in lowercase | `Demo` and `demo` are the same account, without needing a second, normalized column. |
| One-hour tokens, no refresh tokens | Less code and nothing extra to store. The cost is logging in again after an hour, and a token cannot be revoked before it expires. |
| Endpoints need a login by default | Forgetting a setting on a new endpoint leaves it locked instead of open. A test lists the public ones. |
| Rate limit on login and register | 10 requests per minute per IP address slows down password guessing. There is no lockout per account, which keeps the user data minimal. |
| Passwords need 6 characters, but no symbols or digits | Length adds more strength than forced symbols, which people tend to add in predictable ways. |
| The demo password is in the repository | It lets you try the app straight away. That is only acceptable because this runs on localhost. |
