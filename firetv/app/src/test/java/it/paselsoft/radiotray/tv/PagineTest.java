package it.paselsoft.radiotray.tv;

import static org.junit.Assert.*;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.Map;
import java.util.TreeMap;
import org.junit.*;
import org.junit.rules.TemporaryFolder;

public class PagineTest {
    @Rule public TemporaryFolder dir = new TemporaryFolder();
    private final Map<String, String> app = new TreeMap<>(Map.of("index.html", "a1", "tv.js", "t1", "film/film.js", "f1"));
    private final Map<String, String> site = new TreeMap<>(Map.of("index.html", "a2", "tv.js", "t1", "film/film.js", "f2", "nuova/index.html", "n2"));
    private int downloads;

    private static InputStream from(Map<String, String> m, String f) throws IOException {
        if (!m.containsKey(f)) throw new FileNotFoundException(f);
        return new ByteArrayInputStream(m.get(f).getBytes(StandardCharsets.UTF_8));
    }
    private Pagine pages(int version) { return new Pagine(dir.getRoot(), version, f -> from(app, f)); }
    private String list() {
        StringBuilder s = new StringBuilder();
        site.forEach((f, t) -> s.append(Pagine.sha256(t.getBytes(StandardCharsets.UTF_8))).append("  ./").append(f).append('\n'));
        return s.toString();
    }
    private InputStream site(String list, String f) throws IOException {
        if (f.equals(Pagine.ELENCO)) return new ByteArrayInputStream(list.getBytes(StandardCharsets.UTF_8));
        downloads++;
        return from(site, f);
    }
    private static String text(Pagine p, String f, boolean main) throws IOException {
        try (InputStream in = p.open(f, main)) { return new String(in.readAllBytes(), StandardCharsets.UTF_8); }
    }

    @Test public void nuoveSoloDallaPaginaDopo() throws IOException {
        Pagine p = pages(1);
        assertEquals("a1", text(p, "index.html", true));
        assertTrue(p.update(f -> site(list(), f)));
        assertEquals("tv.js non è cambiato: non si riscarica", 3, downloads);
        assertEquals("la pagina aperta resta com'era", "f1", text(p, "film/film.js", false));
        assertEquals("a2", text(p, "index.html", true));
        assertEquals("f2", text(p, "film/film.js", false));
        assertEquals("n2", text(p, "nuova/index.html", true));
        assertFalse("niente di nuovo", p.update(f -> site(list(), f)));
        assertEquals(3, downloads);
        assertEquals("resta dopo il riavvio", "a2", text(pages(1), "index.html", true));
        assertEquals("app nuova: le sue pagine", "a1", text(pages(2), "index.html", true));
    }

    @Test public void fileDiversoDallImpronta() throws IOException {
        Pagine p = pages(1);
        String before = list();
        site.put("film/film.js", "a metà pubblicazione");
        assertThrows(IOException.class, () -> p.update(f -> site(before, f)));
        assertEquals("a1", text(p, "index.html", true));
        assertEquals("a1", text(pages(1), "index.html", true));
        assertTrue("al controllo dopo riesce", p.update(f -> site(list(), f)));
        assertEquals("a2", text(p, "index.html", true));
    }

    @Test public void elenchiNonValidi() {
        Pagine p = pages(1);
        String sha = Pagine.sha256(new byte[0]);
        for (String bad : new String[] {"", "<html>404</html>", sha + "  ./index.html\n", list() + sha + "  ./../fuori.js\n", list() + sha + "  /etc/x.js\n", list() + sha + "  ./dati.json\n"})
            assertThrows(bad, IOException.class, () -> p.update(f -> site(bad, f)));
    }

    @Test public void tipi() {
        assertEquals("text/html", Pagine.type("film/index.html"));
        assertNull("i dati arrivano sempre dal sito", Pagine.type("film/catalogo.json"));
        assertNull(Pagine.type("../x.js"));
        assertNull(Pagine.type("film"));
    }
}
