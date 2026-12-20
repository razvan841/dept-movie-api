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
3. Open http://localhost:8080 and log in with the demo account below, or register with a new account.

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

A password needs at least 8 characters, a digit and an
uppercase letter.
Send the token with other requests as `Authorization: Bearer <token>`.

All search parameters can be combined, for example
`/api/movies/search?director=spielberg&yearFrom=1990&yearTo=1999&minRating=7`. None is required: without any
filter, you get the most popular movies. With several genres, a movie must have all of them, or at least one when you add
`anyGenre=true`: `genre=27&genre=35&anyGenre=true`.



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

The app uses these endpoints of `https://api.themoviedb.org`:

| TMDB endpoint | Used for |
|---|---|
| `GET /search/movie` | Every search with a title. It also matches original, translated and alternative titles, but it can only filter by a single year and adult content. The backend applies all other filters to the movies it returns. |
| `GET /discover/movie` | Searches without a title, actor or director. TMDB applies the filters itself, and returns the most popular movies first. It has no text search. |
| `GET /search/person` | Finds the people behind the name of an actor or director. |
| `GET /person/{id}` | Returns one person. The app adds `movie_credits` with `append_to_response`: every movie they worked on, and what they did. The backend applies the filters. Together with a title, it tells which of the movies that were found are theirs. |
| `GET /movie/{id}` | Returns everything about one movie, for the movie page, your own lists, and the movies that recommendations are based on. Extras such as the cast are separate endpoints, but `append_to_response` adds up to 20 of them to the same request. The app adds `credits`, for the directors and cast. |


</details>

## Recommendations

"Recommended for you" sorts the search results. Every movie gets one score:

```
score = w × taste + (1 - w) × reviews        w = feedback / (feedback + 5), at most 0.8
```

`feedback` is the number of movies a user liked, disliked, saved or favorited. Without feedback only the reviews count,
with 5 movies both parts count equally, and from 20 movies on taste counts for 80%. The feedback is capped at a max of 80% of the final score.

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
| TMDB's answers are cached for an hour | Sorting, going to another page and repeating a search need no new TMDB requests, and a higher limit only loads the extra movies. All users share the cache. Ratings and popularity change daily, so an hour is recent enough. |
| The cache has two layers | .NET's `HybridCache` keeps answers in the app's memory, which is fastest, and in Redis, which survives a restart of the app. When several users search for the same thing at once, only one request goes to TMDB. |
| TMDB requests are retried twice | Short problems go unnoticed. An attempt may take 3 seconds and a request with its retries 10, so nobody waits long for an error. Requests that TMDB rejects, for example because of a wrong token, are not retried. |
| Secrets come from `.env` | Git ignores that file, so they are never committed. The app refuses to start if one it needs is missing. |
| PostgreSQL and Redis only listen on `127.0.0.1` | You can open them with a database viewer on your own machine, but they are not reachable from the network. |
| Usernames are stored in lowercase | `Demo` and `demo` are the same account, without needing a second, normalized column. |
| Recommendations are calculated on demand | Only the interactions are stored. Search results already contain the rating, plot, genres and title, so only the movies with feedback need a request of their own. A new like counts immediately. The 384 numbers of a movie are cached for an hour, like TMDB's answers. |
| The sentence encoder runs inside the app | ONNX Runtime runs the model in C#, on the processor. There is no Python service, extra container or paid API to set up, and no movie data is sent to anyone. |
| The build downloads the model | That keeps a large file out of Git. The version is fixed and checked with a hash. |
| One-hour tokens, no refresh tokens | Less code and nothing extra to store. The cost is logging in again after an hour, and a token cannot be revoked before it expires. |
| Rate limit on login and register | 10 requests per minute per IP address slows down password guessing. |
| Passwords need 8 characters, a digit and an uppercase letter | That rules out the easiest ones to guess. The page shows these rules when you register, and the API checks them as well. |
| Each search uses the TMDB endpoint that fits | No single one can do everything. The table above shows which one is used when. |
| With a title, the app only uses TMDB's title search, and filters what it returns | One simple rule for every combination. The app keeps loading pages until enough movies pass the filters, so you always get as many as you asked for when they exist. That is usually fast: 100 movies called "hello" with at least one review take less than half a second. A common title with strict filters is the exception. "the" with Tom Hanks goes through all 500 pages that TMDB gives for one search, which takes about 25 seconds the first time. After that, the answers come from the cache. |
| The page asks who you mean for actors and directors | "Hanks" fits 15 actors, and several actors are called Michael Jordan. The page shows what each of them is known for. Someone with exactly the name you typed comes first, then the person whose movies in that role have the most votes. With both an actor and a director, the page asks about the actor first. TMDB returns 20 people at a time, so typing more of the name finds the others. |


