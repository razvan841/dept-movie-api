# dept-movie-api

**Stack:** ASP.NET Core (.NET 10), PostgreSQL, Redis, plain JavaScript with Tailwind.
Movie data comes from [TMDB](https://www.themoviedb.org/).

**Status:** all [implementation phases](#implementation-phases) are finished.

## Run it

Docker is required

1. Copy `.env.example` to `.env` and fill it in:
   - `POSTGRES_PASSWORD`
   - `Jwt__SigningKey`: at least 32 characters. Use `openssl rand -base64 48` to generate a secure one.
   - `Tmdb__AccessToken`: the "API Read Access Token" from the API settings of a free [TMDB](https://www.themoviedb.org/) account.
2. Run `docker compose up --build`. The first build also downloads the model that encodes text (23 MB).
3. Open http://localhost:8080 and log in with the demo account below, or register.

The tables and a demo account are created on startup. On the very first start, the log shows one failed
query on `__EFMigrationsHistory`. That is expected: it is how Entity Framework finds out the database is empty.

**Demo account:** username `demo`, password `Demo-movies1`.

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
| `GET /api/movies/{id}` | Yes | Returns the details of one movie, with the first 10 actors and your own interactions with it. Add `?actor=Stan Lee` to include that actor as well when they come later in the cast |
| `PUT /api/movies/{id}/{type}` | Yes | Adds an interaction with a movie. The type is `like`, `dislike`, `watchlist` or `favorite`. Returns all your interactions with that movie |
| `DELETE /api/movies/{id}/{type}` | Yes | Removes an interaction, and returns the ones that are left |
| `GET /api/me/movies/{type}` | Yes | Lists your movies of one type, for example `/api/me/movies/watchlist?page=2`. The last one added comes first, 20 per page |
| `GET /api/genres` | Yes | Lists the genres to filter on |
| `GET /health` | No | Reports whether PostgreSQL and Redis are reachable |

Register and login take `{"userName": "...", "password": "..."}`. A password needs at least 8 characters, a digit and an
uppercase letter.
Send the token with other requests as `Authorization: Bearer <token>`.

All search parameters can be combined, for example
`/api/movies/search?director=spielberg&yearFrom=1990&yearTo=1999&minRating=7`. None is required by itself, but a search
needs at least one parameter other than `includeAdult`, `sort`, `limit` and `page`.



When several people fit the name of the actor or director, there are no results yet. Instead, `actorChoices` and
`directorChoices` list those people, with their ID, name, number of movies and three best-known movies. Search again with
the ID of the person you mean, as `actorId` or `directorId`.

### Errors

Every error is JSON in the same format, [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457). The text is in `detail`,
or in `errors` when specific fields are wrong. 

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

The app uses these endpoints of `https://api.themoviedb.org/3`:

| TMDB endpoint | Used for |
|---|---|
| `GET /search/movie` | Every search with a title. It also matches original, translated and alternative titles, but it can only filter by a single year and adult content. The backend applies all other filters to the movies it returns. |
| `GET /discover/movie` | Searches with only filters, so without a title, actor or director. TMDB applies the filters itself, and returns the most popular movies first. It has no text search. |
| `GET /search/person` | Finds the people behind the name of an actor or director. |
| `GET /person/{id}` | Returns one person. The app adds `movie_credits` with `append_to_response`: every movie they worked on, and what they did. The backend applies the filters. Together with a title, it tells which of the movies that were found are theirs. |
| `GET /movie/{id}` | Returns everything about one movie, for the movie page, your own lists, and the movies that recommendations are based on. Extras such as the cast are separate endpoints, but `append_to_response` adds up to 20 of them to the same request. The app adds `credits`, for the directors and cast. |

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

## Recommendations

"Recommended for you" sorts the search results. Every movie gets one score:

```
score = w × taste + (1 - w) × reviews        w = feedback / (feedback + 5), at most 0.8
```

`feedback` is the number of movies a user liked, disliked, saved or favorited. Without feedback only the reviews count,
with 5 movies both parts count equally, and from 20 movies on taste counts for 80%. The reviews always keep the other 20%.

**Taste** is content-based: it compares what movies are about. The plot and title count for 60%, and the genres for 40%.

The plot and title go through a sentence encoder as one text. The encoder is
[all-MiniLM-L6-v2](https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2), a small model from the BERT family with an
Apache 2.0 license.

Each of TMDB's 19 genres adds one more number: whether the movie has that genre or not.

The user's taste is the sum of the movies they gave feedback on: a favorite counts for 1, a like for 0.6, the watchlist
for 0.3 and a dislike for -0.5. The cosine similarity between that sum and a movie is its taste score.

**Reviews** is the rating, corrected for the number of reviews:

```
reviews = (number of reviews × rating + 100 × 6) / (number of reviews + 100) / 10
```

A movie with a 10 from 2 reviews counts as a 6.1, while an 8 from 5,000 reviews stays an 8.



## Decisions

| Decision | Why |
|---|---|
| TMDB as the movie API | It is free for non-commercial use, and one search call returns title, release date, plot and genres. IMDb's own API is a paid product. |
| One API project and one test project | The app is small. A project per layer would add files without making it easier to follow. |
| Code is grouped by its role, not by feature | `Endpoints` handle the requests and call `Services`, which hold the logic. Those get movies from `Tmdb` and user data from `Data`. `Models` is what goes in and out of the API, and `Setup` configures it all at startup. Movies, interactions and recommendations use each other too much to keep them apart by feature. |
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
| Interactions only store the user, the movie ID, the type and the time | TMDB stays the source of all movie data, so nothing in our own database gets outdated. The user, movie and type together are the primary key, so the same interaction cannot be stored twice. |
| A dislike replaces a like and a favorite, and the other way around | Opposite opinions about the same movie make no sense, and would confuse the recommendations. The watchlist is separate: it says what you want to see, not what you think of it. |
| `PUT` and `DELETE` instead of one request that switches | Sending the same request twice, for example after a bad connection, gives the same result. |
| Adding an interaction locks the user's row | Requests of one user that arrive at the same time are handled one by one. Otherwise a like and a dislike could both be stored. |
| Your own lists get their movies through the TMDB cache | A page needs up to 20 TMDB requests the first time, because TMDB can only return one movie per request. After that they come from the cache. |
| Recommendations are calculated on demand | Only the interactions are stored. Search results already contain the rating, plot, genres and title, so only the movies with feedback need a request of their own. A new like counts immediately. The 384 numbers of a movie are cached for an hour, like TMDB's answers. |
| Genres are compared separately from the text | As part of the text, they got lost between the words of the plot. In the check above, that version only reached 13% and 16%. |
| Cosine similarity, without training a model | It needs no data from other users and works from the first like. The cost is that nobody can say what each of the 384 numbers means. |
| The sentence encoder runs inside the app | ONNX Runtime runs the model in C#, on the processor. There is no Python service, extra container or paid API to set up, and no movie data is sent to anyone. |
| The compact version of the model | It is 23 MB instead of 90 MB, because it stores rounded numbers. In the check above, it did as well as the full model. |
| The build downloads the model | That keeps a large file out of Git. The version is fixed and checked with a hash. |
| TMDB's terms | They restrict using its data with machine learning. Here an existing model reads the plots, genres and titles, and nothing is trained on them. This is a local demo that is not deployed. Check the terms before using it for anything else. |
| One-hour tokens, no refresh tokens | Less code and nothing extra to store. The cost is logging in again after an hour, and a token cannot be revoked before it expires. |
| Tokens have no start time | Docker's clock on Windows can jump back a few seconds. A new token would then be "not valid yet", and you would land on the login page again. |
| Endpoints need a login by default | Forgetting a setting on a new endpoint leaves it locked instead of open. A test lists the public ones. |
| Rate limit on login and register | 10 requests per minute per IP address slows down password guessing. There is no lockout per account, which keeps the user data minimal. |
| Passwords need 8 characters, a digit and an uppercase letter | That rules out the easiest ones to guess. The page shows these rules when you register, and the API checks them as well. |
| Each search uses the TMDB endpoint that fits | No single one can do everything. The table above shows which one is used when. |
| With a title, the app only uses TMDB's title search, and filters what it returns | One simple rule for every combination. The app keeps loading pages until enough movies pass the filters, so you always get as many as you asked for when they exist. That is usually fast: 100 movies called "hello" with at least one review take less than half a second. A common title with strict filters is the exception. "the" with Tom Hanks goes through all 500 pages that TMDB gives for one search, which takes about 25 seconds the first time. After that, the answers come from the cache. |
| A new search cancels the previous one | A search through hundreds of pages would otherwise continue after you reset the form or look for something else. |
| Several genres means all of them | Every extra filter narrows the search, so genres do too. |
| Sorting reorders the movies that are shown | It works the same for every kind of search. Letting TMDB sort by rating would put movies with a single 10/10 review on top. |
| At most 500 movies per search | Without a title and filters together, that takes 25 or a few more TMDB requests. They are sent 10 at a time, because TMDB allows about 40 per second. |
| Extra pages make up for repeated movies | TMDB returns some movies on two pages: the first 100 most popular movies with 500 reviews held only 94 different ones. Repeats are dropped, and more pages are loaded until the limit is reached. |
| The page asks who you mean | "Hanks" fits 15 actors, and several actors are called Michael Jordan. The page shows what each of them is known for. Someone with exactly the name you typed comes first, then the person whose movies in that role have the most votes. With both an actor and a director, the page asks about the actor first. TMDB returns 20 people at a time, so typing more of the name finds the others. |
| The page address contains the search | The back button, a reload and a shared link all show the same results. |
| The genre list is in the code | TMDB's 19 genres rarely change, and this saves a request. |
| The API serves the web page, from `src/MovieApi/frontend` | One address for both means no CORS setup. |
| Browsers check for new page files on every visit | Without this, a browser can combine a new page with an old script after an update, and the page breaks. Unchanged files are not downloaded again. |
| Tailwind comes from a CDN | It needs no build step. The version is fixed and checked with a hash. The cost is that the page needs internet access for its styling. |
| The browser keeps the token in `localStorage` | You stay logged in when you open a movie in a new tab. Scripts on the page can read it, so movie texts are only ever added as plain text, never as HTML. |
| Tests use a fake TMDB | They run without a token, and can imitate missing data on purpose. |
| The demo password is in the repository | It lets you try the app straight away. That is only acceptable because this runs on localhost. |
