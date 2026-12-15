-- ALEXANDRIA - migracao 0001 (esquema inicial do MVP).
-- Fonte: docs/DATA-MODEL.md 2.6 (copiado sem alteracao de logica; 1 divergencia documentada no limite de rects: 500).
-- Nao editar depois de liberada: o checksum em schema_migration recusa banco com script alterado.
-- A tabela schema_migration, journal_mode e application_id sao criados pelo migrador, nao por este script.


------------------------------------------------------------------ book
CREATE TABLE book (
    id           TEXT    NOT NULL PRIMARY KEY
                 CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    title        TEXT    NOT NULL CHECK (length(trim(title)) > 0),
    author       TEXT,
    publisher    TEXT,
    year         INTEGER CHECK (year IS NULL OR year BETWEEN 1 AND 9999),
    description  TEXT,
    meta_source  TEXT    NOT NULL DEFAULT 'filename'
                 CHECK (meta_source IN ('pdf', 'filename', 'manual')),
    title_sort   TEXT    NOT NULL,            -- titulo normalizado pelo app (minusculas, sem acento)
    author_sort  TEXT    NOT NULL DEFAULT '', -- idem
    search_key   TEXT    NOT NULL,            -- titulo + autor + editora normalizados, para LIKE
    created_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_book_created_at ON book (created_at DESC);
CREATE INDEX ix_book_title_sort ON book (title_sort, id);
CREATE INDEX ix_book_author_sort ON book (author_sort, title_sort, id);

------------------------------------------------------------------ book_file
CREATE TABLE book_file (
    id                 TEXT    NOT NULL PRIMARY KEY
                       CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id            TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    rel_path           TEXT    NOT NULL
                       CHECK (length(rel_path) > 0 AND rel_path NOT LIKE '/%' AND rel_path NOT LIKE '%:%'
                              AND instr('/' || rel_path || '/', '/../') = 0 AND instr(rel_path, char(92)) = 0),
    original_filename  TEXT    NOT NULL CHECK (length(original_filename) > 0),
    format             TEXT    NOT NULL DEFAULT 'pdf' CHECK (format IN ('pdf')),
    size_bytes         INTEGER NOT NULL CHECK (size_bytes > 0),
    sha256             TEXT    NOT NULL CHECK (length(sha256) = 64 AND sha256 = lower(sha256)),
    page_count         INTEGER NOT NULL CHECK (page_count >= 1),
    file_mtime_utc     TEXT    NOT NULL CHECK (file_mtime_utc GLOB '????-??-??T??:??:??.???Z'),
    imported_at        TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (imported_at GLOB '????-??-??T??:??:??.???Z'),
    verified_at        TEXT    CHECK (verified_at IS NULL OR verified_at GLOB '????-??-??T??:??:??.???Z'),
    -- estado de extracao e indexacao
    index_state        TEXT    NOT NULL DEFAULT 'not_started'
                       CHECK (index_state IN ('not_started', 'running', 'completed', 'partial', 'no_text', 'error')),
    index_error_code   TEXT
                       CHECK (index_error_code IS NULL OR index_error_code IN
                              ('password_protected', 'damaged', 'not_a_pdf', 'empty', 'extractor_crash',
                               'page_errors', 'unexpected')),
    index_error_detail TEXT,
    pages_with_text    INTEGER CHECK (pages_with_text IS NULL OR pages_with_text >= 0),
    pages_failed       INTEGER CHECK (pages_failed IS NULL OR pages_failed >= 0),
    extractor          TEXT,                  -- ex.: 'pdfium'
    extractor_version  TEXT,                  -- ex.: '157.0.8100'
    normalizer_version INTEGER,
    indexed_at         TEXT    CHECK (indexed_at IS NULL OR indexed_at GLOB '????-??-??T??:??:??.???Z'),
    created_at         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (updated_at GLOB '????-??-??T??:??:??.???Z'),
    CHECK (index_state <> 'error' OR index_error_code IS NOT NULL),
    CHECK (index_error_code IS NULL OR index_state IN ('error', 'partial'))
);
-- MVP: um arquivo por livro. Para permitir varios arquivos no futuro, basta DROP deste indice.
CREATE UNIQUE INDEX ux_book_file_book ON book_file (book_id);
-- NAO e unico: o gestor pode escolher "importar mesmo assim" (DEC-003).
CREATE INDEX ix_book_file_sha256 ON book_file (sha256);
CREATE UNIQUE INDEX ux_book_file_rel_path ON book_file (rel_path);

------------------------------------------------------------------ reading_progress
CREATE TABLE reading_progress (
    book_id      TEXT    NOT NULL PRIMARY KEY REFERENCES book (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),
    page_fraction REAL   NOT NULL DEFAULT 0 CHECK (page_fraction >= 0 AND page_fraction <= 1),  -- fracao da altura da pagina no topo
    zoom         REAL    CHECK (zoom IS NULL OR (zoom >= 0.5 AND zoom <= 4.0)),   -- NULL = "ajustar"
    last_read_at TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (last_read_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_reading_progress_last_read ON reading_progress (last_read_at DESC);

------------------------------------------------------------------ bookmark
CREATE TABLE bookmark (
    id         TEXT    NOT NULL PRIMARY KEY
               CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id    TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page       INTEGER NOT NULL CHECK (page >= 1),
    created_at TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
               CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    UNIQUE (book_id, page)
);

------------------------------------------------------------------ highlight
CREATE TABLE highlight (
    id               TEXT    NOT NULL PRIMARY KEY
                     CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id          TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page             INTEGER NOT NULL CHECK (page >= 1),          -- pagina FISICA do PDF, 1-based
    rects            TEXT    NOT NULL                              -- [[x0,y0,x1,y1],...] normalizados 0..1
                     CHECK (json_valid(rects) AND json_type(rects) = 'array'
                            AND json_array_length(rects) BETWEEN 1 AND 500),
    geom_version     INTEGER NOT NULL DEFAULT 1,
    page_width_pt    REAL    CHECK (page_width_pt IS NULL OR page_width_pt > 0),    -- diagnostico (opcional): caixa visivel, sem rotacao
    page_height_pt   REAL    CHECK (page_height_pt IS NULL OR page_height_pt > 0),
    page_rotate      INTEGER CHECK (page_rotate IS NULL OR page_rotate IN (0, 90, 180, 270)),  -- /Rotate da pagina (diagnostico)
    quote            TEXT    NOT NULL CHECK (length(quote) > 0),
    quote_prefix     TEXT    NOT NULL DEFAULT '',
    quote_suffix     TEXT    NOT NULL DEFAULT '',
    color            TEXT    NOT NULL DEFAULT 'gold' CHECK (length(color) BETWEEN 1 AND 32),
    anchor_file_hash TEXT    NOT NULL CHECK (length(anchor_file_hash) = 64),
    anchor_status    TEXT    NOT NULL DEFAULT 'ok'
                     CHECK (anchor_status IN ('ok', 'reanchored', 'needs_review', 'lost')),
    created_at       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                     CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                     CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_highlight_book_page ON highlight (book_id, page);

------------------------------------------------------------------ note
CREATE TABLE note (
    id           TEXT    NOT NULL PRIMARY KEY
                 CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id      TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),
    highlight_id TEXT    REFERENCES highlight (id) ON DELETE SET NULL,
    body         TEXT    NOT NULL DEFAULT '',
    created_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_note_book_page ON note (book_id, page);
CREATE UNIQUE INDEX ux_note_highlight ON note (highlight_id) WHERE highlight_id IS NOT NULL;

-- Nota ligada a destaque deve ser do mesmo livro e da mesma pagina (CHECK nao enxerga outra tabela).
CREATE TRIGGER trg_note_link_ins BEFORE INSERT ON note
WHEN NEW.highlight_id IS NOT NULL
BEGIN
    SELECT RAISE(ABORT, 'note.highlight_id: destaque de outro livro ou outra pagina')
    WHERE NOT EXISTS (SELECT 1 FROM highlight h
                      WHERE h.id = NEW.highlight_id AND h.book_id = NEW.book_id AND h.page = NEW.page);
END;
CREATE TRIGGER trg_note_link_upd BEFORE UPDATE OF highlight_id, book_id, page ON note
WHEN NEW.highlight_id IS NOT NULL
BEGIN
    SELECT RAISE(ABORT, 'note.highlight_id: destaque de outro livro ou outra pagina')
    WHERE NOT EXISTS (SELECT 1 FROM highlight h
                      WHERE h.id = NEW.highlight_id AND h.book_id = NEW.book_id AND h.page = NEW.page);
END;

------------------------------------------------------------------ document_page (texto por pagina)
CREATE TABLE document_page (
    id           INTEGER NOT NULL PRIMARY KEY,   -- alias de rowid: e o rowid do indice FTS5
    book_file_id TEXT    NOT NULL REFERENCES book_file (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),   -- pagina FISICA (a mesma do PDF.js)
    label        TEXT,                                 -- rotulo impresso (/PageLabels), NULL se o PDF nao tiver
    status       TEXT    NOT NULL DEFAULT 'ok' CHECK (status IN ('ok', 'error')),   -- paginas sem texto NAO sao gravadas
    text_raw     TEXT,                                 -- saida do extrator antes da normalizacao; NULL = nao guardado (decisao em aberto)
    text_index   TEXT    NOT NULL DEFAULT '',          -- normalizado: o que o FTS5 indexa e o snippet mostra
    char_count   INTEGER NOT NULL DEFAULT 0 CHECK (char_count >= 0),
    UNIQUE (book_file_id, page)
);

CREATE VIRTUAL TABLE document_page_fts USING fts5 (
    text_index,
    content = 'document_page',
    content_rowid = 'id',
    tokenize = 'unicode61 remove_diacritics 2'
);

CREATE TRIGGER trg_document_page_ai AFTER INSERT ON document_page BEGIN
    INSERT INTO document_page_fts (rowid, text_index) VALUES (NEW.id, NEW.text_index);
END;
CREATE TRIGGER trg_document_page_ad AFTER DELETE ON document_page BEGIN
    INSERT INTO document_page_fts (document_page_fts, rowid, text_index) VALUES ('delete', OLD.id, OLD.text_index);
END;
CREATE TRIGGER trg_document_page_au AFTER UPDATE OF text_index ON document_page BEGIN
    INSERT INTO document_page_fts (document_page_fts, rowid, text_index) VALUES ('delete', OLD.id, OLD.text_index);
    INSERT INTO document_page_fts (rowid, text_index) VALUES (NEW.id, NEW.text_index);
END;

------------------------------------------------------------------ updated_at automatico (so se o app nao o alterou)
CREATE TRIGGER trg_book_touch AFTER UPDATE ON book
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE book SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_book_file_touch AFTER UPDATE ON book_file
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE book_file SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_highlight_touch AFTER UPDATE ON highlight
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE highlight SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_note_touch AFTER UPDATE ON note
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE note SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
