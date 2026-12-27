"""Verify the home page's reading order, links and image-free design."""
import sys
from html.parser import HTMLParser

class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.in_main = False
        self.ids = []
        self.links = set()
        self.images = 0
        self.headings = 0
        self.in_nav = False
        self.nav_links = set()

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == "main":
            self.in_main = True
        if tag == "nav" and a.get("aria-label") == "Main navigation":
            self.in_nav = True
        if tag == "a" and self.in_nav:
            self.nav_links.add(a.get("href"))
        if not self.in_main:
            return
        if "id" in a:
            self.ids.append(a["id"])
        if tag == "a":
            self.links.add(a.get("href"))
        if tag == "h1":
            self.headings += 1
        if tag in ("img", "picture"):
            self.images += 1

    def handle_endtag(self, tag):
        if tag == "main":
            self.in_main = False
        if tag == "nav":
            self.in_nav = False

page = Page()
with open(sys.argv[1], encoding="utf-8") as source:
    page.feed(source.read())
expected = ["formation-title", "practices-heading", "gatherings-heading", "fraternity-heading"]
positions = [page.ids.index(value) for value in expected]
assert positions == sorted(positions), page.ids
assert page.headings == 1, page.headings
assert page.images == 0, page.images
assert {"/weekly", "/scripture", "/calendar", "/discussions", "/documents", "/weekly#formation-archive"} <= page.links, page.links
assert "/readings" not in page.links, "Advent readings must be linked through the formation archive, not the home page"
assert {"/weekly", "/scripture", "/calendar", "/discussions", "/documents"} <= page.nav_links, page.nav_links
print("Formation-first homepage sections, routes and image-free markup verified.")
