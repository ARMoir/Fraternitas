"""Check native Scripture disclosures and edition-specific external links."""
import sys
from html.parser import HTMLParser
from urllib.parse import urlparse, parse_qs

class Parser(HTMLParser):
    folds = 0
    links = 0
    controls = 0
    text_nodes = 0
    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == "details" and "scripture-fold" in a.get("class", "").split():
            self.folds += 1
            assert "open" not in a, "Scripture must start collapsed"
        if tag == "button" and "data-scripture-speak" in a:
            assert a.get("type") == "button" and a.get("data-reference"), a
            self.controls += 1
        if tag == "span" and "data-scripture-text" in a:
            self.text_nodes += 1
        if tag == "a":
            url = urlparse(a.get("href", ""))
            if url.hostname == "www.biblegateway.com" and url.path == "/passage/":
                query = parse_qs(url.query)
                assert query.get("version") == ["RSVCE"], query
                assert query.get("interface") == ["print"], query
                assert query.get("search"), query
                assert a.get("target") == "_blank", a
                self.links += 1

parser = Parser()
with open(sys.argv[1], encoding="utf-8") as file:
    parser.feed(file.read())
assert parser.folds == int(sys.argv[2]), parser.folds
assert parser.links == parser.folds, parser.links
assert parser.controls == parser.folds, parser.controls
assert parser.text_nodes >= parser.controls, parser.text_nodes
print("All Scripture panels start collapsed with direct RSVCE print-view links.")
