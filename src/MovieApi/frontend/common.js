const $ = id => document.getElementById(id);

async function api(path, body) {
  const headers = {};
  const token = localStorage.getItem('token');
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body) headers['Content-Type'] = 'application/json';

  let response;
  try {
    response = await fetch(path, { method: body ? 'POST' : 'GET', headers, body: body && JSON.stringify(body) });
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
