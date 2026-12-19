const emptyTexts = {
  favorite: 'You have no favorites yet. Open a movie to add it.',
  watchlist: 'Your watchlist is empty. Open a movie to add it.',
  like: 'You have not liked any movies yet.',
  dislike: 'You have not disliked any movies yet.'
};

async function showList() {
  const params = new URLSearchParams(location.search);
  const type = params.get('type') in emptyTexts ? params.get('type') : 'favorite';
  for (const link of $('lists').children)
    if (link.search === `?type=${type}`) link.ariaCurrent = 'page';

  const address = page => `?${new URLSearchParams({ type, page })}`;
  const { results, page, totalPages, totalResults } = await api(`/api/me/movies/${type}${address(params.get('page') ?? 1)}`);
  // Removing a movie can make the last page disappear.
  if (totalPages && page > totalPages) return location.replace(address(totalPages));

  $('status').textContent = totalResults === 0 ? emptyTexts[type] : totalResults === 1 ? '1 movie.' : `${totalResults} movies.`;
  $('results').replaceChildren(...movieCards(results));
  showPager(page, totalPages, page => location.href = address(page));
}

showList().catch(error => {
  $('status').textContent = error.message;
  $('status').classList.add('text-red-700');
});

// Browsers can also bring back the whole page as it was before you changed a movie.
addEventListener('pageshow', event => {
  if (event.persisted) location.reload();
});
