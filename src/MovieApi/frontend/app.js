const form = $('search-form');
let latestSearch = 0;

form.elements.yearFrom.max = form.elements.yearTo.max = new Date().getFullYear();

async function start() {
  if (!localStorage.getItem('token')) {
    if (sessionStorage.getItem('returnTo')) $('login-error').textContent = 'Please log in to continue.';
    $('login').hidden = false;
    return;
  }

  const genres = await api('/api/genres');
  $('genres').append(...genres.map(genre => {
    const checkbox = element('input', 'accent-sky-700');
    checkbox.type = 'checkbox';
    checkbox.name = 'genre';
    checkbox.value = genre.id;
    return element('label', 'flex cursor-pointer items-center gap-2 rounded px-2 py-1 hover:bg-slate-100 has-checked:bg-sky-100', checkbox, genre.name);
  }));
  $('search').hidden = $('log-out').hidden = false;
  form.elements.title.focus();
  await search();
}

function showGenreNames() {
  const names = [...$('genres').querySelectorAll(':checked')].map(checkbox => checkbox.parentElement.textContent);
  $('genre-names').textContent = names.join(', ') || 'Any';
}

// The address of the page holds the whole search, so the back button, a reload and a shared link all work.
async function search() {
  const params = new URLSearchParams(location.search);
  form.reset();
  for (const field of form.elements) {
    const values = params.getAll(field.name);
    if (field.type === 'checkbox') field.checked = values.includes(field.value);
    else if (values.length) field.value = values[0];
  }
  showGenreNames();

  const thisSearch = ++latestSearch;
  $('results').replaceChildren();
  $('pager').hidden = true;
  $('status').textContent = '';
  $('status').classList.remove('text-red-700');
  if (!location.search) return;

  $('status').textContent = 'Searching...';
  try {
    const data = await api(`/api/movies/search?${params}`);
    if (thisSearch === latestSearch) showResults(data, Number(form.elements.limit.value));
  } catch (error) {
    if (thisSearch !== latestSearch) return;
    $('status').textContent = error.message;
    $('status').classList.add('text-red-700');
  }
}

function go(params) {
  history.pushState(null, '', `?${params}`);
  search();
}

function goToPage(page) {
  const params = new URLSearchParams(location.search);
  params.set('page', page);
  go(params);
}

function showResults({ results, page, totalPages, totalResults, totalMatches, actor, director }, limit) {
  const count = totalResults === 0 ? 'No movies found' : totalResults === 1 ? '1 movie' : `${totalResults} movies`;
  $('status').textContent = [
    actor && `Actor: ${actor}.`,
    director && `Director: ${director}.`,
    totalMatches > limit
      ? `${count} from the first ${limit} of ${totalMatches.toLocaleString('en')} matches. Load more movies or be more specific to see others.`
      : `${count}.`
  ].filter(Boolean).join(' ');

  $('results').replaceChildren(...results.map(movie => {
    const card = element('a', 'flex gap-4 rounded-lg border border-slate-200 bg-white p-3 hover:border-sky-700',
      poster(movie, 'h-36 w-24 shrink-0 rounded'),
      element('div', 'min-w-0 flex-1',
        element('h2', 'font-semibold', `${movie.title} (${movie.releaseDate?.slice(0, 4) ?? 'year unknown'})`),
        element('p', 'text-sm text-slate-600', [rating(movie), ...movie.genres].join(' · ')),
        element('p', 'mt-1 line-clamp-3', movie.overview || 'No plot available.')));
    card.href = `movie.html?${new URLSearchParams(actor ? { id: movie.id, actor } : { id: movie.id })}`;
    return element('li', '', card);
  }));

  $('pager').hidden = totalPages < 2;
  $('page').textContent = `Page ${page} of ${totalPages}`;
  $('previous').disabled = page <= 1;
  $('next').disabled = page >= totalPages;
  $('previous').onclick = () => goToPage(page - 1);
  $('next').onclick = () => goToPage(page + 1);
}

$('login').addEventListener('submit', async event => {
  event.preventDefault();
  $('login-error').textContent = '';
  try {
    const { accessToken } = await api(`/api/auth/${event.submitter.value}`, Object.fromEntries(new FormData(event.target)));
    localStorage.setItem('token', accessToken);
    const returnTo = sessionStorage.getItem('returnTo');
    sessionStorage.removeItem('returnTo');
    location.replace(returnTo ?? location.href);
  } catch (error) {
    $('login-error').textContent = error.message;
  }
});

form.addEventListener('submit', event => {
  event.preventDefault();
  go(new URLSearchParams([...new FormData(form)].filter(([, value]) => value)));
});

$('genres').addEventListener('change', showGenreNames);

// The genre list closes like a normal dropdown.
addEventListener('click', event => {
  if (!$('genre-picker').contains(event.target)) $('genre-picker').open = false;
});
addEventListener('keydown', event => {
  if (event.key === 'Escape') $('genre-picker').open = false;
});

$('sort').addEventListener('change', () => {
  if (location.search) form.requestSubmit();
});

$('log-out').addEventListener('click', () => {
  localStorage.removeItem('token');
  location.href = '/';
});

addEventListener('popstate', search);

start().catch(error => $('message').textContent = error.message);
