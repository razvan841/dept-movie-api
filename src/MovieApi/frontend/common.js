const $ = id => document.getElementById(id);

async function api(path, { method = 'GET', body, signal } = {}) {
  const headers = {};
  const token = localStorage.getItem('token');
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body) headers['Content-Type'] = 'application/json';

  let response;
  try {
    // Without no-store, the back button can show an old answer, such as a movie you just removed from a list.
    response = await fetch(path, { method, headers, body: body && JSON.stringify(body), cache: 'no-store', signal });
  } catch {
    throw new Error('We cannot reach the server. Please check your connection and try again.');
  }

  const data = await response.json().catch(() => null);
  if (response.ok) return data;

  // No token, or an expired one: go to the login form, and come back here afterwards.
  if (response.status === 401 && !path.startsWith('/api/auth/')) {
    localStorage.removeItem('token');
    sessionStorage.setItem('returnTo', location.href);
    location.replace('/');
    return new Promise(() => {});
  }

  const validationErrors = Object.values(data?.errors ?? {}).flat().join(' ');
  throw new Error(validationErrors || data?.detail || data?.title || 'Something went wrong. Please try again in a moment.');
}

// Movie texts come from outside, so they are only ever added as text, never as HTML.
function element(tag, className, ...content) {
  const node = document.createElement(tag);
  node.className = className;
  node.append(...content);
  return node;
}

function poster(movie, className) {
  if (!movie.posterUrl)
    return element('div', `${className} flex items-center justify-center bg-slate-200 text-sm text-slate-600`, 'No poster');

  const image = element('img', `${className} object-cover`);
  image.src = movie.posterUrl;
  image.alt = '';
  image.loading = 'lazy';
  return image;
}

function rating(movie) {
  return movie.voteCount ? `★ ${movie.rating.toFixed(1)} (${movie.voteCount.toLocaleString('en')} reviews)` : 'No reviews yet';
}

// Opened from a search for an actor, the movie page always includes that actor.
function movieCards(movies, actor) {
  return movies.map(movie => {
    const card = element('a', 'flex gap-4 rounded-lg border border-slate-200 bg-white p-3 hover:border-sky-700',
      poster(movie, 'h-36 w-24 shrink-0 rounded'),
      element('div', 'min-w-0 flex-1',
        element('h2', 'font-semibold', `${movie.title} (${movie.releaseDate?.slice(0, 4) ?? 'year unknown'})`),
        element('p', 'text-sm text-slate-600', [rating(movie), ...movie.genres].join(' · ')),
        element('p', 'mt-1 line-clamp-3', movie.overview || 'No plot available.')));
    card.href = `movie.html?${new URLSearchParams(actor ? { id: movie.id, actor } : { id: movie.id })}`;
    return element('li', '', card);
  });
}

function showPager(page, totalPages, goToPage) {
  $('pager').hidden = totalPages < 2;
  $('page').textContent = `Page ${page} of ${totalPages}`;
  $('previous').disabled = page <= 1;
  $('next').disabled = page >= totalPages;
  $('previous').onclick = () => goToPage(page - 1);
  $('next').onclick = () => goToPage(page + 1);
}
