function people(label, role, names) {
  const links = names.flatMap((name, index) => {
    const link = element('a', 'text-sky-700 underline', name);
    link.href = `/?${new URLSearchParams({ [role]: name })}`;
    return index ? [', ', link] : [link];
  });
  return element('p', '', `${label} `, ...links);
}

async function showMovie() {
  const params = new URLSearchParams(location.search);
  const id = params.get('id') ?? '';
  // Set when you come from a search for an actor, so the cast always includes them.
  const actor = params.get('actor') ?? '';
  const movie = await api(`/api/movies/${encodeURIComponent(id)}?${new URLSearchParams({ actor })}`);
  document.title = movie.title;

  const released = movie.releaseDate && new Date(movie.releaseDate).toLocaleDateString('en-GB', { dateStyle: 'long', timeZone: 'UTC' });
  const facts = [released, movie.runtimeMinutes && `${movie.runtimeMinutes} minutes`, rating(movie)].filter(Boolean);

  const text = element('div', 'flex min-w-0 flex-1 flex-col gap-3', element('h1', 'text-3xl font-bold', movie.title));
  if (movie.tagline) text.append(element('p', 'italic text-slate-600', movie.tagline));
  text.append(
    element('p', 'text-slate-600', facts.join(' · ')),
    element('p', 'text-slate-600', movie.genres.join(', ')),
    element('p', '', movie.overview || 'No plot available.'));
  if (movie.directors.length) text.append(people('Directed by', 'director', movie.directors));
  if (movie.cast.length) text.append(people('With', 'actor', movie.cast));

  $('movie').replaceChildren(poster(movie, 'h-96 w-64 shrink-0 rounded'), text);
}

$('back').hidden = history.length < 2;
$('back').addEventListener('click', () => history.back());

showMovie().catch(error => $('movie').replaceChildren(element('p', 'text-red-700', error.message)));
