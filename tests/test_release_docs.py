"""Check both public setup paths against the tracked installer and host pins, offline."""
import hashlib
import json
from pathlib import Path
import re
import unittest
from urllib.parse import unquote, urlsplit


ROOT = Path(__file__).resolve().parents[1]
UPSTREAM = 'https://github.com/router-for-me/Cli-Proxy-API-Management-Center'
PROJECT = 'https://github.com/Jackson-Xxc/codex-lan-switcher'
INSTALLER = ROOT / 'Install-CodexLan.ps1'
DIGEST = hashlib.sha256(INSTALLER.read_bytes()).hexdigest()


def read(path):
    return path.read_text(encoding='utf-8-sig')


def pin(name):
    return re.search(rf"^{name} = '([^']+)'", read(ROOT / 'host/host.py'), re.M)[1]


VERSION = pin('VERSION')
PANEL = pin('PANEL_VERSION')
DOWNLOADS = f'{PROJECT}/releases/download/v{VERSION}/'
FOLDERS = {'zh': ROOT / 'docs', 'en': ROOT / 'docs/en'}


class ReleaseDocs(unittest.TestCase):
    def test_setup_prompts(self):
        self.assertIn(f"$version = '{VERSION}'", read(INSTALLER))
        for language, folder in FOLDERS.items():
            page = read(folder / 'index.html')
            payload = re.search(r'<script type="application/json" id="commands">(.*?)</script>', page, re.S)
            commands = json.loads(payload[1])
            for role in ('client', 'host'):
                with self.subTest(language=language, role=role):
                    prompt = read(folder / 'commands' / f'{role}.txt').strip()
                    self.assertEqual(commands[role], prompt)
                    self.assertIn(DOWNLOADS + 'Install-CodexLan.ps1', prompt)
                    self.assertIn(DIGEST, prompt)
                    self.assertIn(f'-Role {role.title()}', prompt)
                    self.assertIn(f'-Language {language}', prompt)
                    if role == 'host':
                        self.assertIn(PANEL, prompt)
                        self.assertIn('-StageOnly', prompt)
            self.assertIn(DIGEST, read(folder / 'guides/start.md'))

    def test_downloads_and_panel(self):
        for language, folder in FOLDERS.items():
            readme = ROOT / ('README.md' if language == 'zh' else 'README.en.md')
            for path in (readme, folder / 'index.html', folder / 'guides/start.md'):
                with self.subTest(path=path.relative_to(ROOT)):
                    text = read(path)
                    for role in ('Client', 'Host'):
                        self.assertIn(DOWNLOADS + f'CodexLan{role}-v{VERSION}-win-x64.zip', text)
                    self.assertRegex(text, re.escape(UPSTREAM) + r'[)"]')
                    self.assertIn(f'{UPSTREAM}/releases/tag/v{PANEL}', text)
            self.assertIn(pin('PANEL_SHA'), read(folder / 'guides/development.md'))
        quick_start = read(ROOT / 'host/START-HERE.txt')
        self.assertIn(UPSTREAM, quick_start)
        self.assertIn(PANEL, quick_start)

    def test_document_links(self):
        paths = [ROOT / 'README.md', ROOT / 'README.en.md']
        for folder in FOLDERS.values():
            paths.extend([folder / 'index.html', *(folder / 'guides').glob('*.md')])
        for path in paths:
            text = read(path)
            links = re.findall(r'\]\(([^)]+)\)', text) + re.findall(r'(?:href|src)="([^"]+)"', text)
            for link in links:
                url = urlsplit(link)
                if link.startswith(PROJECT + '/blob/main/'):
                    target = ROOT / unquote(url.path.split('/blob/main/', 1)[1])
                elif url.netloc or url.scheme or not url.path:
                    continue
                else:
                    target = (path.parent / unquote(url.path)).resolve()
                with self.subTest(path=path.relative_to(ROOT), link=link):
                    self.assertTrue(target.is_relative_to(ROOT))
                    self.assertTrue(target.exists())
                    if url.fragment and target.suffix == '.md':
                        headings = re.findall(r'^#{1,6} (.+)$', read(target), re.M)
                        anchors = {re.sub(r'[^\w -]', '', h.lower()).replace(' ', '-') for h in headings}
                        self.assertIn(unquote(url.fragment), anchors)

    def test_desktop_translations(self):
        texts = read(ROOT / 'src/Language.cs')
        keys = set(re.findall(r'^\s*\{\s*("(?:[^"\\]|\\.)*")\s*,', texts, re.M))
        for source in [*(ROOT / 'src').rglob('*.cs'), ROOT / 'host/HostWindow.cs']:
            for literal in re.findall(r'Lang\.T\(("(?:[^"\\]|\\.)*")\)', read(source)):
                self.assertIn(literal, keys, f'{source.name} lacks an English translation for {literal}')


if __name__ == '__main__':
    unittest.main()
