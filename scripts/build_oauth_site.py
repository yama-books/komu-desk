"""Build only explicitly reviewed public OAuth pages; never copy repository data."""
from argparse import ArgumentParser
from html.parser import HTMLParser
from pathlib import Path
import re
import shutil
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "site-draft" / "oauth"
FILES = ("index.html", "privacy.html", "terms.html", "style.css")
class Inspect(HTMLParser):
    def __init__(self):
        super().__init__()
        self.links = []
        self.robots = []
        self.unsafe = []
    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag in ("script", "iframe", "form", "object", "embed", "base") or any(k.startswith("on") for k in a):
            self.unsafe.append(tag)
        if tag == "meta" and a.get("name", "").lower() == "robots":
            self.robots.append(a.get("content", "").lower())
        for key in ("href", "src", "action"):
            if key in a:
                self.links.append(a[key])

def build(destination, publication):
    destination = destination.resolve()
    # Only an explicitly named, new output folder can be written.
    if destination.exists():
        raise ValueError("output already exists")
    contents = {}
    for name in FILES:
        src = SOURCE / name
        if src.is_symlink() or not src.is_file():
            raise ValueError("invalid source: " + name)
        content = src.read_text(encoding="utf-8")
        if name.endswith(".html"):
            parser = Inspect()
            parser.feed(content)
            if parser.unsafe:
                raise ValueError("active content is not allowed")
            local = set()
            for link in parser.links:
                u = urlsplit(link)
                if not u.scheme and not u.netloc:
                    if u.path not in FILES:
                        raise ValueError("unexpected local link: " + link)
                    local.add(u.path)
                elif u.scheme != "https" or u.hostname not in ("github.com", "developers.google.com"):
                    raise ValueError("unexpected external link: " + link)
            if not set(FILES).issubset(local):
                raise ValueError("missing page navigation")
            draft = "noindex" in " ".join(parser.robots) or bool(re.search("未公開版|未確定|公開前に確定|公開前に確認|公開準備用|審査準備用原稿", content))
            if publication and draft:
                raise ValueError("publication blocked: draft text or robots marker remains")
        if name.endswith(".css") and re.search(r"url\s*\(|@import", content, re.I):
            raise ValueError("external CSS resources forbidden")
        contents[name] = content
    destination.mkdir(parents=True)
    for name, content in contents.items():
        (destination / name).write_text(content, encoding="utf-8")
    (destination / ".nojekyll").touch()
    print("PASS: allowlisted static pages, navigation and privacy gates")

if __name__ == "__main__":
    parser = ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--publication", action="store_true")
    args = parser.parse_args()
    build(args.output, args.publication)
