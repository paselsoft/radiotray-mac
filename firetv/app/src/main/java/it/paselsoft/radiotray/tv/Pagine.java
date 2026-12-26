package it.paselsoft.radiotray.tv;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Le pagine del sito: quelle dentro l'app, o quelle più recenti scaricate dal sito.
 * Il sito pubblica pagine.txt, con l'impronta SHA-256 di ogni file: se è cambiato si scarica tutto in una cartella nuova,
 * che si usa solo quando è completa e verificata, dalla prima pagina aperta dopo. Così non si mescolano mai due versioni.
 */
class Pagine {
    /** Da dove si legge un file: le risorse dell'app oppure il sito. */
    interface Fonte { InputStream open(String file) throws IOException; }

    static final String ELENCO = "pagine.txt";
    private static final int MAX = 4 << 20;
    private static final Map<String, String> TYPES = Map.of("html", "text/html", "js", "text/javascript", "css", "text/css",
            "png", "image/png", "webmanifest", "application/manifest+json");

    private final File base;
    private final Fonte app;
    private volatile File current;   // null: le pagine dentro l'app
    private volatile File next;

    /** La versione dell'app fa parte del nome: un'app nuova riparte dalle sue pagine, non da quelle scaricate dalla vecchia. */
    Pagine(File dir, int version, Fonte app) {
        this.app = app;
        base = new File(dir, "pagine-" + version);
        File[] old = dir.listFiles((d, n) -> n.startsWith("pagine-") && !n.equals(base.getName()));
        if (old != null) for (File f : old) delete(f);
        String id = "";
        try (InputStream in = new FileInputStream(new File(base, "attuale"))) { id = new String(read(in), StandardCharsets.UTF_8); }
        catch (IOException e) { /* mai scaricate */ }
        if (id.matches("[0-9a-f]{64}") && new File(base, id).isDirectory()) current = new File(base, id);
        File[] sets = base.listFiles(File::isDirectory);
        if (sets != null) for (File f : sets) if (!f.equals(current)) delete(f);
    }

    /** Il tipo di una pagina dell'app, o null se il file va chiesto a internet (i dati). */
    static String type(String file) { return safe(file) ? TYPES.get(file.substring(file.lastIndexOf('.') + 1)) : null; }

    private static boolean safe(String file) { return file.matches("[A-Za-z0-9_-]+(/[A-Za-z0-9_-]+)*\\.[a-z]+"); }

    /** main: è la pagina stessa, non un suo script; solo lì si passa alla versione appena scaricata. */
    InputStream open(String file, boolean main) throws IOException {
        if (main && next != null) { current = next; next = null; }
        File set = current;
        if (set != null) {
            File f = new File(set, file);
            if (f.isFile()) return new FileInputStream(f);
        }
        return app.open(file);
    }

    /** Scarica le pagine nuove, se ce ne sono. Va chiamato da un solo thread, non quello principale. */
    boolean update(Fonte site) throws IOException {
        byte[] list;
        try (InputStream in = site.open(ELENCO)) { list = read(in); }
        String id = sha256(list);
        File last = next != null ? next : current;
        if (last != null && last.getName().equals(id)) return false;

        Map<String, String> files = new LinkedHashMap<>();
        for (String line : new String(list, StandardCharsets.UTF_8).split("\n")) {
            if (line.isEmpty()) continue;
            String[] p = line.split(" [ *](\\./)?", 2);   // il formato di sha256sum
            if (p.length != 2 || !p[0].matches("[0-9a-f]{64}") || type(p[1]) == null) throw new IOException("elenco non valido: " + line);
            files.put(p[1], p[0]);
        }
        if (!files.containsKey("index.html") || !files.containsKey("tv.js")) throw new IOException("elenco incompleto");

        File tmp = new File(base, "nuove");
        delete(tmp);
        for (Map.Entry<String, String> e : files.entrySet()) {
            byte[] data = same(e.getKey(), e.getValue());
            if (data == null) {
                try (InputStream in = site.open(e.getKey())) { data = read(in); }
                if (!sha256(data).equals(e.getValue())) throw new IOException("impronta diversa: " + e.getKey());
            }
            write(new File(tmp, e.getKey()), data);
        }
        File set = new File(base, id);
        delete(set);
        if (!tmp.renameTo(set)) throw new IOException("cartella non rinominata");
        File mark = new File(base, "attuale.tmp");
        write(mark, id.getBytes(StandardCharsets.UTF_8));
        if (!mark.renameTo(new File(base, "attuale"))) throw new IOException("versione non salvata");
        next = set;
        return true;
    }

    /** Il file che c'è già, se è identico a quello del sito. */
    private byte[] same(String file, String sha) {
        try (InputStream in = open(file, false)) {
            byte[] data = read(in);
            return sha256(data).equals(sha) ? data : null;
        } catch (IOException e) { return null; }
    }

    private static byte[] read(InputStream in) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] b = new byte[16384];
        for (int n; (n = in.read(b)) > 0; ) {
            out.write(b, 0, n);
            if (out.size() > MAX) throw new IOException("file troppo grande");
        }
        return out.toByteArray();
    }

    private static void write(File f, byte[] data) throws IOException {
        File dir = f.getParentFile();
        if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("cartella non creata");
        try (FileOutputStream out = new FileOutputStream(f)) { out.write(data); out.getFD().sync(); }
    }

    private static void delete(File f) {
        File[] in = f.listFiles();
        if (in != null) for (File x : in) delete(x);
        f.delete();
    }

    static String sha256(byte[] data) {
        try {
            StringBuilder s = new StringBuilder();
            for (byte b : MessageDigest.getInstance("SHA-256").digest(data)) s.append(String.format("%02x", b));
            return s.toString();
        } catch (NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }
}
