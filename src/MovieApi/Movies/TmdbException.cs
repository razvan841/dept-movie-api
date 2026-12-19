using System.Net;

namespace MovieApi.Movies;

// The message is shown to users.
public class TmdbException(Exception cause) : Exception(
    (cause as HttpRequestException)?.StatusCode switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "We cannot get any movies, at the moment. Please try again later",
        HttpStatusCode.TooManyRequests =>
            "Too many people are searching right now. Please try again in a few seconds.",
        _ => "Our movie source TMDB is not responding right now. Please try again in a moment."
    }, cause);
