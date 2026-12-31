import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { ColorModeProvider } from './colorMode';
import { sample } from './test/sample';
import { texts } from './texts';

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
const none = () => new Response(null, { status: 204 });
const issue = (code: string) => json({ code, parameters: {} }, 422);

/** Renders the program. The server gives these answers in this order. */
function start(...answers: (Response | Error | Promise<Response>)[]) {
  const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>();
  for (const answer of answers) {
    if (answer instanceof Error) fetch.mockRejectedValueOnce(answer);
    else fetch.mockImplementationOnce(() => Promise.resolve(answer));
  }
  // Only the requests about the ICD take part in this order. The rest of the program gets empty answers.
  vi.stubGlobal('fetch', (url: string, init?: RequestInit) => {
    if (url.startsWith('/api/icd')) return fetch(url, init);
    return Promise.resolve(json(url === '/api/recorder' ? { state: 'Stopped', id: null } : []));
  });
  render(
    <ColorModeProvider>
      <App />
    </ColorModeProvider>,
  );
  return { fetch, user: userEvent.setup() };
}

const fileInput = () => screen.getByLabelText<HTMLInputElement>(texts.chooseFile);
const definitions = () => new File(['\n\u0001'], 'baseline.binpb');
const item = (name: RegExp) => screen.getByRole('treeitem', { name });

describe('states', () => {
  it('shows progress while loading, then the empty state', async () => {
    let answer!: (r: Response) => void;
    start(new Promise<Response>((resolve) => (answer = resolve)));
    expect(screen.getByRole('progressbar')).toBeTruthy();
    answer(none());
    expect(await screen.findByText(texts.noIcdTitle)).toBeTruthy();
    expect(screen.queryByRole('progressbar')).toBeNull();
  });

  it('offers to try again if the server does not answer', async () => {
    const { user } = start(new TypeError('failed'), json(sample));
    expect(await screen.findByText(texts.unreachable)).toBeTruthy();
    await user.click(screen.getByRole('button', { name: texts.tryAgain }));
    expect(await screen.findByText('Bakery 1.0.0')).toBeTruthy();
  });

  it('leaves the first failure when the server answers again, also with a refusal', async () => {
    const { user } = start(new TypeError('failed'), issue('icd-file-invalid'), none());
    await screen.findByText(texts.unreachable);
    await user.upload(fileInput(), definitions());
    expect(await screen.findByText(texts.issues['icd-file-invalid'])).toBeTruthy();
    expect(screen.getByText(texts.noIcdTitle)).toBeTruthy();
    expect(screen.queryByRole('button', { name: texts.tryAgain })).toBeNull();
  });

  it('keeps the ICD if a file is refused, until the error is closed', async () => {
    const { user } = start(json(sample), issue('icd-file-invalid'));
    await screen.findByText('Bakery 1.0.0');
    await user.upload(fileInput(), definitions());
    expect(await screen.findByText(texts.issues['icd-file-invalid'])).toBeTruthy();
    expect(screen.getByText('Bakery 1.0.0')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: texts.close }));
    expect(screen.queryByRole('alert')).toBeNull();
  });
});

describe('loading a file', () => {
  it('asks for trust before a package is sent', async () => {
    const { fetch, user } = start(none(), json(sample));
    await screen.findByText(texts.noIcdTitle);
    const file = new File(['PK'], 'Bakery.1.0.0.nupkg');

    await user.upload(fileInput(), file);
    await screen.findByText(texts.trustQuestion);
    await user.click(screen.getByRole('button', { name: texts.cancel }));
    expect(fetch).toHaveBeenCalledTimes(1);

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await user.upload(fileInput(), file);
    await user.click(await screen.findByRole('button', { name: texts.confirmLoad }));
    expect(await screen.findByText('Bakery 1.0.0')).toBeTruthy();
    expect(fetch.mock.calls[1][1]?.body).toBe(file);
  });

  it('asks for trust if a package has another name, and on a dropped package', async () => {
    const { fetch } = start(none());
    await screen.findByText(texts.noIcdTitle);
    fireEvent.drop(window, { dataTransfer: { types: ['Files'], files: [new File(['PK'], 'baseline.binpb')] } });
    expect(await screen.findByText(texts.trustQuestion)).toBeTruthy();
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('sends the same file again with name and version', async () => {
    const { fetch, user } = start(none(), issue('icd-identity-required'), json(sample));
    await screen.findByText(texts.noIcdTitle);
    const file = definitions();
    await user.upload(fileInput(), file);

    const load = await screen.findByRole<HTMLButtonElement>('button', { name: texts.confirmLoad });
    expect(load.disabled).toBe(true);
    await user.type(screen.getByRole('textbox', { name: /Name/ }), 'Bakery');
    await user.type(screen.getByRole('textbox', { name: /Version/ }), '1.0.0');
    await user.click(load);

    expect(await screen.findByText('Bakery 1.0.0')).toBeTruthy();
    expect(fetch.mock.calls[2][0]).toBe('/api/icd?name=Bakery&version=1.0.0');
    expect(fetch.mock.calls[2][1]?.body).toBe(file);
  });
});

describe('messages', () => {
  it('searches, shows that nothing matches, and clears with Escape', async () => {
    const { user } = start(json(sample));
    const search = await screen.findByRole('textbox', { name: texts.searchLabel });
    await user.type(search, 'kitchen');
    expect(screen.queryByRole('treeitem', { name: /OvenReading/ })).toBeNull();
    expect(item(/Order/)).toBeTruthy();

    await user.type(search, 'zzz');
    expect(screen.getByText(texts.noMatch)).toBeTruthy();
    await user.click(screen.getByRole('button', { name: texts.clearSearch }));
    expect(item(/OvenReading/)).toBeTruthy();

    await user.type(search, 'order{Escape}');
    expect((search as HTMLInputElement).value).toBe('');
  });

  it('is one tab stop, and the selection follows the arrow keys', async () => {
    const { user } = start(json(sample));
    await screen.findByText(texts.noSelection);
    const list = () => within(screen.getByRole('tree', { name: texts.messageList }));
    const stops = () => list().getAllByRole('treeitem').filter((e) => e.tabIndex === 0);
    expect(stops()).toHaveLength(1);

    item(/^oven/).focus();
    await user.keyboard('{ArrowDown}');
    expect(item(/OvenReading/).getAttribute('aria-selected')).toBe('true');
    expect(screen.getByRole('heading', { name: 'OvenReading' })).toBeTruthy();
    expect(screen.getByText('Topic name')).toBeTruthy();

    await user.keyboard('{End}');
    expect(document.activeElement).toBe(item(/Order/));
    expect(screen.getByRole('heading', { name: 'Order' })).toBeTruthy();
    await user.keyboard('{Home}{ArrowLeft}');
    expect(item(/^oven/).getAttribute('aria-expanded')).toBe('false');
    expect(screen.queryByRole('treeitem', { name: /OvenReading/ })).toBeNull();
    expect(stops()).toHaveLength(1);
  });

  it('opens a structure that contains itself one level at a time', async () => {
    const { user } = start(json(sample));
    await screen.findByText(texts.noSelection);
    await user.click(item(/OvenReading/));
    expect(screen.queryByRole('treeitem', { name: /^label/ })).toBeNull();

    item(/^history/).focus();
    await user.keyboard('{ArrowRight}');
    expect(screen.getAllByRole('treeitem', { name: /^next/ })).toHaveLength(1);
    await user.keyboard('{ArrowDown}{ArrowDown}{ArrowRight}');
    expect(screen.getAllByRole('treeitem', { name: /^next/ })).toHaveLength(2);

    await user.click(item(/^state/));
    expect(item(/^IDLE/)).toBeTruthy();
    item(/^history/).focus();
    await user.keyboard('{ArrowLeft}');
    expect(screen.queryByRole('treeitem', { name: /^next/ })).toBeNull();
  });
});
