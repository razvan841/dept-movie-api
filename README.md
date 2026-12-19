# dept-movie-api

A small website for searching movie information, built for the DEPT® backend case.

**Stack:** ASP.NET Core (.NET 10), PostgreSQL, Redis, plain JavaScript with Tailwind.
Movie data comes from [TMDB](https://www.themoviedb.org/).

**Status:** phases 0 to 3 of the [implementation phases](#implementation-phases) are finished.

## Run it

You need Docker.

1. Copy `.env.example` to `.env` and fill it in:
   - `POSTGRES_PASSWORD`: anything you like, letters and digits only.
   - `Jwt__SigningKey`: at least 32 characters. `openssl rand -base64 48` generates a good one.
   - `Tmdb__AccessToken`: the "API Read Access Token" from the API settings of a free [TMDB](https://www.themoviedb.org/) account.
2. Run `docker compose up --build`.
3. Open http://localhost:8080 and log in with the demo account below, or register.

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
| `GET /api/movies/search` | Yes | Finds movies, 20 per page |
| `GET /api/movies/{id}` | Yes | Returns the details of one movie, with the first 10 actors. Add `?actor=Stan Lee` to include that actor as well when they come later in the cast |
| `GET /api/genres` | Yes | Lists the genres to filter on |
| `GET /health` | No | Reports whether PostgreSQL and Redis are reachable |

Register and login take `{"userName": "...", "password": "..."}`.
Send the token with other requests as `Authorization: Bearer <token>`.

All search parameters can be combined, for example
`/api/movies/search?director=spielberg&yearFrom=1990&yearTo=1999&minRating=7`. None is required by itself, but a search
needs at least one parameter other than `includeAdult`, `sort`, `limit` and `page`.

| Parameter | Meaning |
|---|---|
| `title`, `actor`, `director` | Text to look for, at most 100 characters each |
| `yearFrom`, `yearTo` | Release years, from 1930 to the current year. Use the same value twice for a single year |
| `genre` | Genre ID, from `/api/genres`. Repeat it to find movies that have all of those genres: `genre=27&genre=35` |
| `minRating` | Minimum rating, from 0 to 10 |
| `minVotes` | Minimum number of reviews. TMDB calls them votes |
| `includeAdult` | `true` to include adult movies. They are left out by default |
| `sort` | `rating` or `votes` (number of reviews), highest first, or `newest` or `oldest` by release date. It reorders the loaded movies |
| `limit` | How many movies to load, from 1 to 500. The default is 100 |
| `page` | Page number, from 1 to 25 |

In the response, `totalResults` counts the movies you can page through, and `totalMatches` is how many there were before
the limit. For a title with filters, which uses two TMDB endpoints, that is the smaller of their two totals.
`actor` and `director` contain the full names of the people that were found.

### Errors

Every error is JSON in the same format, [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457). The text is in `detail`,
or in `errors` when specific fields are wrong. It is written for users, and the page shows it as it is.
Technical details only go to the log.

| Status | When |
|---|---|
| 400 | A field has a wrong value, for example "Year from must be a whole number." |
| 401 | Not logged in, the token has expired, or the username or password is wrong |
| 404 | The movie or address does not exist |
| 409 | The username is already taken |
| 415 | The request is not JSON |
| 429 | Too many requests. The `Retry-After` header says how many seconds to wait |
| 500 | Something unexpected went wrong on our side |
| 503 | TMDB does not respond, is too busy, or does not accept our access token |

## TMDB

This website uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

The app uses these endpoints of `https://api.themoviedb.org/3`:

| TMDB endpoint | Used for |
|---|---|
| `GET /search/movie` | Searches with a title. It also matches original, translated and alternative titles, but it can only filter by a single year and adult content. |
| `GET /discover/movie` | Searches with filters, and without an actor or director. TMDB applies the filters itself, and returns the most popular movies first. It has no text search, so a title with filters uses this endpoint and the one above. |
| `GET /search/person` | Finds the people behind the name of an actor or director. |
| `GET /person/{id}/movie_credits` | Returns every movie a person worked on, and what they did. Our backend applies the filters. |
| `GET /movie/{id}` | Returns everything about one movie, for the movie page. Extras such as the cast are separate endpoints, but `append_to_response` adds up to 20 of them to the same request. The app adds `credits`, for the directors and cast. |

Discover can search by person too, but it cannot tell a director from the rest of the crew. For Steven Spielberg it
returned 177 movies, including *Shrek*, while he directed 45. That is why people are looked up through their credits.

### Example movie record

This is what TMDB knows about *Inception*, as returned by `GET /movie/27205`. Long lists are shortened.
The app uses the title, tagline, plot (`overview`), release date, runtime, genres, rating, vote count, poster,
directors and cast.

<details>
<summary>The movie itself</summary>

```json
{
  "adult": false,
  "backdrop_path": "/8ZTVqvKDQ8emSGUEMjsS4yHAwrp.jpg",
  "belongs_to_collection": null,
  "budget": 160000000,
  "genres": [ { "id": 28, "name": "Action" }, { "id": 878, "name": "Science Fiction" }, { "id": 80, "name": "Crime" } ],
  "homepage": "https://www.warnerbros.com/movies/inception",
  "id": 27205,
  "imdb_id": "tt1375666",
  "origin_country": [ "US", "GB" ],
  "original_language": "en",
  "original_title": "Inception",
  "overview": "Cobb, a skilled thief who commits corporate espionage by infiltrating the subconscious of his targets is offered a chance to regain his old life as payment for a task considered to be impossible: \"inception\", the implantation of another person's idea into a target's subconscious.",
  "popularity": 70.6432,
  "poster_path": "/ljsZTbVsrQSqZgWeep2B1QiDKuh.jpg",
  "production_companies": [
    {
      "id": 174,
      "logo_path": "/zhD3hhtKB5qyv7ZeL4uLpNxgMVU.png",
      "name": "Warner Bros. Pictures",
      "origin_country": "US"
    }
  ],
  "production_countries": [ { "iso_3166_1": "GB", "name": "United Kingdom" } ],
  "release_date": "2010-07-15",
  "revenue": 839030630,
  "runtime": 148,
  "softcore": false,
  "spoken_languages": [ { "english_name": "English", "iso_639_1": "en", "name": "English" } ],
  "status": "Released",
  "tagline": "Your mind is the scene of the crime.",
  "title": "Inception",
  "video": false,
  "vote_average": 8.373,
  "vote_count": 41060
}
```

</details>

<details>
<summary>Extras, added with <code>append_to_response</code></summary>

```json
{
  "credits": {
    "cast": [
      {
        "adult": false,
        "gender": 2,
        "id": 6193,
        "known_for_department": "Acting",
        "name": "Leonardo DiCaprio",
        "original_name": "Leonardo DiCaprio",
        "popularity": 8.1654,
        "profile_path": "/wo2hJpn04vbtmh0B9utCFdsQhxM.jpg",
        "cast_id": 1,
        "character": "Dom Cobb",
        "credit_id": "52fe4534c3a368484e04de03",
        "order": 0
      }
    ],
    "crew": [
      {
        "adult": false,
        "gender": 2,
        "id": 525,
        "known_for_department": "Directing",
        "name": "Christopher Nolan",
        "original_name": "Christopher Nolan",
        "popularity": 9.8813,
        "profile_path": "/xuAIuYSmsUzKlUMBFGVZaWsY3DZ.jpg",
        "credit_id": "5e83ac2ee33f830018359a00",
        "department": "Directing",
        "job": "Director"
      }
    ]
  },
  "keywords": {
    "keywords": [
      { "id": 10364, "name": "mission" },
      { "id": 1566, "name": "dreams" },
      { "id": 1930, "name": "kidnapping" }
    ]
  },
  "videos": {
    "results": [
      {
        "iso_639_1": "en",
        "iso_3166_1": "US",
        "name": "35mm Theatrical Trailer #3",
        "key": "cdx31ak4KbQ",
        "site": "YouTube",
        "size": 2160,
        "type": "Trailer",
        "official": false,
        "id": "653c6111c8a5ac00e3a09f82",
        "published_at": "2022-03-07T06:00:19.000Z"
      }
    ]
  },
  "images": {
    "backdrops": [
      {
        "aspect_ratio": 1.778,
        "height": 2160,
        "iso_3166_1": "US",
        "iso_639_1": "en",
        "file_path": "/zSBVQIvx4UIHoFf1oDvixHyIQrz.jpg",
        "vote_average": 3.334,
        "vote_count": 1,
        "width": 3840
      }
    ],
    "logos": [
      {
        "aspect_ratio": 6.904,
        "height": 115,
        "iso_3166_1": "US",
        "iso_639_1": "en",
        "file_path": "/eS5TjZsO30LTfZISyBbPiXshAKd.png",
        "vote_average": 8.034,
        "vote_count": 5,
        "width": 794
      }
    ],
    "posters": [
      {
        "aspect_ratio": 0.667,
        "height": 1500,
        "iso_3166_1": "US",
        "iso_639_1": "en",
        "file_path": "/ljsZTbVsrQSqZgWeep2B1QiDKuh.jpg",
        "vote_average": 7.05,
        "vote_count": 10,
        "width": 1000
      }
    ]
  },
  "release_dates": {
    "results": [
      {
        "iso_3166_1": "NL",
        "release_dates": [
          {
            "certification": "12",
            "descriptors": [],
            "iso_639_1": "",
            "note": "",
            "release_date": "2010-07-22T00:00:00.000Z",
            "type": 3
          }
        ]
      }
    ]
  },
  "watch/providers": {
    "results": {
      "NL": {
        "link": "https://www.themoviedb.org/movie/27205-inception/watch?locale=NL",
        "buy": [
          {
            "logo_path": "/oB7QrPnusUtIpKr8k0YQ12INLeP.png",
            "provider_id": 71,
            "provider_name": "Pathé Thuis",
            "display_priority": 11
          }
        ],
        "flatrate": [
          {
            "logo_path": "/rK1KljqmbvO9HQa1PBFLILWah72.png",
            "provider_id": 8,
            "provider_name": "Netflix",
            "display_priority": 0
          }
        ],
        "rent": [
          {
            "logo_path": "/oB7QrPnusUtIpKr8k0YQ12INLeP.png",
            "provider_id": 71,
            "provider_name": "Pathé Thuis",
            "display_priority": 11
          }
        ]
      }
    }
  },
  "external_ids": {
    "imdb_id": "tt1375666",
    "wikidata_id": "Q25188",
    "facebook_id": "",
    "instagram_id": null,
    "twitter_id": null
  },
  "alternative_titles": { "titles": [ { "iso_3166_1": "KR", "title": "인셉션", "type": "" } ] },
  "translations": {
    "translations": [
      {
        "iso_3166_1": "NL",
        "iso_639_1": "nl",
        "name": "Nederlands",
        "english_name": "Dutch; Flemish",
        "data": {
          "homepage": "",
          "overview": "Dom Cobb is een meesterdief, gespecialiseerd in het achterhalen van waardevolle geheimen in de droomstaat van een mens, wanneer de geest het meest kwetsbaar is. Hij staat nu voor de taak van \"inception\", het implanteren van een idee van een ander in het onderbewustzijn van een doelwit.",
          "runtime": 148,
          "tagline": "",
          "title": ""
        }
      }
    ]
  }
}
```

There are five more: `recommendations` and `similar` (movies, with the same fields as a search result), `reviews`
(author, text and date), `lists` (public TMDB lists that contain the movie) and `changes` (recent edits to the record).

</details>

## Implementation phases

The project is built in phases. Each phase ends with a working and tested app.

| Phase | What it adds | Status |
|---|---|---|
| 0. Setup | The API and test project, Docker Compose with PostgreSQL and Redis, and `/health` | Done |
| 1. Users | Register and log in with bearer tokens, hashed passwords, and a limit on login attempts. Everything else needs a login | Done |
| 2. Movies | Search by title, actor and director, with filters, sorting and pages. The web page, including a page for each movie | Done |
| 3. Reliability | A Redis cache, time limits and retries for TMDB, a request limit per user, and clear error messages | Done |
| 4. Interactions | Like, dislike, watchlist and favorites, stored in PostgreSQL | Next |
| 5. Recommendations | Sort search results by how well they fit a user's taste, based on those interactions | Planned. Needs TMDB's permission first, because its terms restrict use with machine learning |

## Decisions

| Decision | Why |
|---|---|
| TMDB as the movie API | It is free for non-commercial use, and one search call returns title, release date, plot and genres. IMDb's own API is a paid product. |
| One API project and one test project | The app is small. More layers would add files without making it easier to follow. |
| Redis is optional at runtime, PostgreSQL is not | Redis only holds cached data, so losing it should make the app slower, not break it. `/health` reports `Degraded` without Redis and `Unhealthy` without PostgreSQL. |
| Without Redis, the app continues at once | It asks TMDB directly instead of waiting for Redis to come back. If Redis is reachable but hangs, each call gives up after a quarter of a second, instead of the default 5 seconds. `/health` shows when Redis is missing. |
| TMDB's answers are cached for an hour | Sorting, going to another page and repeating a search need no new TMDB requests, and a higher limit only loads the extra movies. All users share the cache. Ratings and popularity change daily, so an hour is recent enough. |
| The cache has two layers | .NET's `HybridCache` keeps answers in the app's memory, which is fastest, and in Redis, which survives a restart of the app. When several users search for the same thing at once, only one request goes to TMDB. |
| TMDB requests are retried twice | Short problems go unnoticed. An attempt may take 3 seconds and a request with its retries 10, so nobody waits long for an error. Requests that TMDB rejects, for example because of a wrong token, are not retried. |
| 60 movie requests per minute per user | That is enough for fast browsing, and it stops a script from using up the requests that TMDB allows us. |
| Secrets come from `.env` | Git ignores that file, so they are never committed. The app refuses to start if one it needs is missing. |
| PostgreSQL and Redis only listen on `127.0.0.1` | You can open them with a database viewer on your own machine, but they are not reachable from the network. |
| A small `Users` table instead of ASP.NET Core Identity | Identity adds four tables, mostly for features this app does not have. Only its password hasher is used, because hashing is easy to get wrong. |
| Usernames are stored in lowercase | `Demo` and `demo` are the same account, without needing a second, normalized column. |
| One-hour tokens, no refresh tokens | Less code and nothing extra to store. The cost is logging in again after an hour, and a token cannot be revoked before it expires. |
| Endpoints need a login by default | Forgetting a setting on a new endpoint leaves it locked instead of open. A test lists the public ones. |
| Rate limit on login and register | 10 requests per minute per IP address slows down password guessing. There is no lockout per account, which keeps the user data minimal. |
| Passwords need 6 characters, but no symbols or digits | Length adds more strength than forced symbols, which people tend to add in predictable ways. |
| Each search uses the TMDB endpoint that fits | No single one can do everything. The table above shows which one is used when. |
| A title with filters combines two TMDB endpoints | No TMDB endpoint can do both. The app loads the first movies that match the title and the first that match the filters, checks each list against the other condition, and merges them. Only keeping movies that are in both lists loses too many, because both stop at the limit: for "star wars" with science fiction, 2 movies were left instead of 44. |
| Several genres means all of them | Every extra filter narrows the search, so genres do too. |
| Sorting reorders the loaded movies | It works the same for every kind of search. Letting TMDB sort by rating would put movies with a single 10/10 review on top. |
| At most 500 movies per search | That takes 25 or a few more TMDB requests per endpoint, sent 10 at a time, because TMDB allows about 40 per second. |
| Extra pages make up for repeated movies | TMDB returns some movies on two pages: the first 100 most popular movies with 500 reviews held only 94 different ones. Repeats are dropped, and more pages are loaded until the limit is reached. |
| People with the same name are told apart by votes | The person whose movies in that role have the most votes wins, unless someone else has exactly the name you typed. The page shows who was found. |
| The page address contains the search | The back button, a reload and a shared link all show the same results. |
| The genre list is in the code | TMDB's 19 genres rarely change, and this saves a request. |
| The API serves the web page, from `src/MovieApi/frontend` | One address for both means no CORS setup. |
| Browsers check for new page files on every visit | Without this, a browser can combine a new page with an old script after an update, and the page breaks. Unchanged files are not downloaded again. |
| Tailwind comes from a CDN | It needs no build step. The version is fixed and checked with a hash. The cost is that the page needs internet access for its styling. |
| The browser keeps the token in `localStorage` | You stay logged in when you open a movie in a new tab. Scripts on the page can read it, so movie texts are only ever added as plain text, never as HTML. |
| Tests use a fake TMDB | They run without a token, and can imitate missing data on purpose. |
| The demo password is in the repository | It lets you try the app straight away. That is only acceptable because this runs on localhost. |
