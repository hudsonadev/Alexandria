-- ALEXANDRIA - migracao 0002 (capa do livro, versao 1.1.0, DEC-055/DEC-058).
-- Fonte: design/alexandria/capa-do-livro/PROPOSTA-DADOS.md 2.1 (aprovada pelo gestor em 2026-12-17). Sem down: voltar = restaurar a copia pre-migracao.
-- Nao editar depois de liberada: o checksum em schema_migration recusa banco com script alterado.
--
-- cover_mode: 'first' = pagina 1 (padrao de todo livro existente), 'page' = pagina escolhida em cover_page, 'drawn' = capa desenhada.
-- cover_page: so vale em 'page' (>= 1). ADD COLUMN nao aceita CHECK de tabela, entao a coerencia modo/pagina fica nos gatilhos abaixo.
-- Nao ha CHECK contra book_file.page_count (outra tabela): a escolha SOBREVIVE a troca do PDF e a leitura trata pagina maior que o total como pagina 1.

ALTER TABLE book ADD COLUMN cover_mode TEXT NOT NULL DEFAULT 'first'
    CHECK (cover_mode IN ('first', 'page', 'drawn'));
ALTER TABLE book ADD COLUMN cover_page INTEGER
    CHECK (cover_page IS NULL OR cover_page >= 1);

CREATE TRIGGER trg_book_cover_ins BEFORE INSERT ON book
WHEN NOT ((NEW.cover_mode = 'page' AND NEW.cover_page IS NOT NULL) OR (NEW.cover_mode <> 'page' AND NEW.cover_page IS NULL))
BEGIN SELECT RAISE(ABORT, 'cover_page so vale com cover_mode = page'); END;

CREATE TRIGGER trg_book_cover_upd BEFORE UPDATE OF cover_mode, cover_page ON book
WHEN NOT ((NEW.cover_mode = 'page' AND NEW.cover_page IS NOT NULL) OR (NEW.cover_mode <> 'page' AND NEW.cover_page IS NULL))
BEGIN SELECT RAISE(ABORT, 'cover_page so vale com cover_mode = page'); END;
