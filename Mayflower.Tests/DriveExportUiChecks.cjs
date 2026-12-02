// Run from MSGAPI: node Mayflower.Tests/DriveExportUiChecks.cjs
// Uses the neighbouring website's installed dependencies, with simulated API responses.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const website = path.resolve(__dirname, '../../MayflowerMewsings');
const webRequire = Module.createRequire(path.join(website, 'package.json'));
const { JSDOM } = webRequire('jsdom');
const dom = new JSDOM('<!doctype html><html><head></head><body><div id="root"></div></body></html>', { url: 'http://localhost:1234/controlpanel' });
for (const name of ['window', 'document', 'navigator', 'HTMLElement', 'Element', 'Node', 'DocumentFragment']) global[name] = dom.window[name];
global.getComputedStyle = dom.window.getComputedStyle.bind(dom.window);
global.IS_REACT_ACT_ENVIRONMENT = true;
Object.defineProperty(window, 'crypto', { value: { randomUUID: require('node:crypto').randomUUID } });
const React = webRequire('react');
const { createRoot } = webRequire('react-dom/client');
const { act } = React;
const source = path.join(website, 'src/pages/controlpanel/DriveExports.jsx');
const compiled = webRequire('@swc/core').transformSync(fs.readFileSync(source, 'utf8'), {
  jsc: { target: 'es2020', parser: { syntax: 'ecmascript', jsx: true }, transform: { react: { runtime: 'classic' } } },
  module: { type: 'commonjs' }
}).code;
const component = new Module(source, module);
component.filename = source;
component.paths = Module._nodeModulePaths(path.dirname(source));
const ordinaryRequire = component.require.bind(component);
component.require = (name) => name.endsWith('common.js')
  ? { settings: { GNTServParams: { apiBaseUrl: 'https://api.example.test/' }, IdServParams: { apiBaseUrl: 'https://api.example.test/' } } }
  : name.endsWith('googleFuncs.jsx') ? { getToken: () => 'website-id-token' }
  : name.endsWith('DuplicateSuggestions.jsx') ? (() => null) : ordinaryRequire(name);
component._compile(compiled, source);
const DriveExports = component.exports.default;
const connection = { connected: true, email: 'genealogy@example.test', connectionId: 'connection-version',
  folderUrl: 'https://drive.google.com/drive/folders/test', latest: null, lastSuccessful: null };
const response = (data, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => data });
const text = () => document.body.textContent;
let root;
async function render(handler) {
  global.fetch = handler;
  root = createRoot(document.getElementById('root'));
  await act(async () => { root.render(React.createElement(DriveExports)); await new Promise(resolve => setTimeout(resolve, 0)); });
}
async function close() { await act(async () => root.unmount()); }
const button = (label) => [...document.querySelectorAll('button')].find(element => element.textContent === label);
async function click(element) { assert.ok(element); await act(async () => { element.click(); await new Promise(resolve => setTimeout(resolve, 0)); }); }

(async () => {
  await render(async (_url, options) => {
    assert.equal(options.headers.Authorization, undefined);
    return response({ configured: false });
  });
  assert.match(text(), /has not been configured/);
  assert.equal(button('Export to Drive'), undefined);
  await close();

  const submissions = [];
  await render(async (url, options) => {
    if (url.endsWith('/config')) return response({ configured: true });
    assert.equal(options.headers.Authorization, 'Bearer website-id-token');
    if (url.endsWith('/connection')) return response(connection);
    if (options.method === 'POST') {
      submissions.push(JSON.parse(options.body));
      return response({ id: 'job', status: 'queued' }, 202);
    }
    return response({ id: 'job', status: 'completed', rows: 7000,
      completedAt: '2026-12-01T14:30:00Z', fileUrl: 'https://drive.google.com/file/d/result',
      metadataUrl: 'https://drive.google.com/file/d/metadata' });
  });
  assert.match(text(), /genealogy@example.test/);
  assert.equal(button('Export to Drive').disabled, false);
  if (process.env.DRIVE_UI_PREVIEW) fs.writeFileSync(process.env.DRIVE_UI_PREVIEW, dom.serialize());
  await click(button('Export to Drive'));
  assert.equal(button('Exporting...').disabled, true);
  assert.equal(submissions[0].connectionId, connection.connectionId);
  await act(async () => { await new Promise(resolve => setTimeout(resolve, 1250)); });
  assert.match(text(), /Exported 7,000 people/);
  assert.equal(document.querySelector('a[href="https://drive.google.com/file/d/result"]').textContent, 'Open in Drive');
  await click(button('Export to Drive'));
  assert.notEqual(submissions[0].requestId, submissions[1].requestId);
  await close();

  const retries = [];
  await render(async (url, options) => {
    if (url.endsWith('/config')) return response({ configured: true });
    if (url.endsWith('/connection')) return response(connection);
    if (options.method === 'POST') {
      retries.push(JSON.parse(options.body));
      if (retries.length === 1) throw new Error('Temporary network interruption');
      return response({ id: 'retry-job', status: 'queued' }, 202);
    }
    return response({ id: 'retry-job', status: 'failed', error: 'Upload interrupted. Retry the export.' });
  });
  await click(button('Export to Drive'));
  assert.match(text(), /Temporary network interruption/);
  await click(button('Export to Drive'));
  assert.equal(retries[0].requestId, retries[1].requestId);
  await act(async () => { await new Promise(resolve => setTimeout(resolve, 1250)); });
  assert.match(text(), /Upload interrupted/);
  assert.equal(document.querySelector('a[href="https://drive.google.com/file/d/result"]'), null);
  await close();
  console.log('Drive export UI checks passed: setup, account display, authenticated requests, destination binding, progress, results, dated requests and retry idempotency.');
  dom.window.close();
})().catch(error => { console.error(error); process.exitCode = 1; dom.window.close(); });
