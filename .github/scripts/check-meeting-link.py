"""Verify the direct link belongs to the correct event and is not a nested anchor."""
import sys
from html.parser import HTMLParser

path, scope, expected = sys.argv[1:]
class Parser(HTMLParser):
    def __init__(self):
        super().__init__()
        self.depth = 0
        self.found = scope == "page"
        self.anchor = None
        self.links = []
    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == "div":
            if self.depth:
                self.depth += 1
            elif a.get("id") == scope or a.get("data-event-id") == scope:
                self.depth = 1
                self.found = True
        if tag == "a" and (self.depth or scope == "page"):
            assert self.anchor is None, "Nested anchor in event markup"
            self.anchor = (a, [])
    def handle_data(self, data):
        if self.anchor:
            self.anchor[1].append(data)
    def handle_endtag(self, tag):
        if tag == "a" and self.anchor:
            a, parts = self.anchor
            if "event-meeting-link" in a.get("class", "").split():
                self.links.append((a, "".join(parts).strip()))
            self.anchor = None
        if tag == "div" and self.depth:
            self.depth -= 1
parser = Parser()
with open(path, encoding="utf-8") as source:
    parser.feed(source.read())
assert parser.found, f"Event scope not found: {scope}"
if expected == "absent":
    assert not parser.links, parser.links
else:
    assert len(parser.links) == 1, parser.links
    a, label = parser.links[0]
    assert label == "Meeting Link", label
    assert a.get("href") == expected, a
    assert a.get("target") == "_blank", a
    assert {"noopener", "noreferrer"}.issubset(a.get("rel", "").split()), a
print(f"Meeting link verified in {path}: {scope}")
