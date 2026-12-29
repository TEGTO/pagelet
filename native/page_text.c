#include "internal.h"

#include <math.h>

static fz_stext_page *read_text(pgl_document *document, int page)
{
    fz_context *ctx = document->ctx;
    const pgl_parsed_page *parsed = pgl_find_parsed(document, page);
    pdf_page *loaded = NULL;
    fz_stext_page *text = NULL;
    fz_device *device = NULL;
    fz_stext_options options = { 0 };

    fz_var(loaded);
    fz_var(text);
    fz_var(device);
    fz_try(ctx)
    {
        // Text off the sheet can't be seen, so selecting or finding it would only confuse.
        options.flags = FZ_STEXT_CLIP;
        if (!parsed)
            loaded = pdf_load_page(ctx, document->pdf, page);
        text = fz_new_stext_page(ctx, parsed ? fz_bound_display_list(ctx, parsed->list) : pdf_bound_page(ctx, loaded, FZ_CROP_BOX));
        device = fz_new_stext_device(ctx, text, &options);
        // Not through parse_page: a search visits every page and would push out the ones on screen.
        if (parsed)
            fz_run_display_list(ctx, parsed->list, device, fz_identity, fz_infinite_rect, &document->cookie);
        else
            pdf_run_page(ctx, loaded, device, fz_identity, &document->cookie);
        fz_close_device(ctx, device);
    }
    fz_always(ctx)
    {
        fz_drop_device(ctx, device);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
    {
        fz_drop_stext_page(ctx, text);
        fz_rethrow(ctx);
    }
    return text;
}

typedef struct
{
    pgl_letter *letters;
    int capacity;
    int count;
} letter_list;

static void add_letter(letter_list *list, int code, fz_rect box)
{
    if (list->count < list->capacity)
    {
        pgl_letter letter = { code, box.x0, box.y0, box.x1, box.y1 };
        list->letters[list->count] = letter;
    }
    list->count++;
}

pgl_status pgl_page_letters(pgl_document *document, int page, pgl_letter *letters, int capacity, int *count)
{
    fz_context *ctx = document->ctx;
    fz_stext_page *text = NULL;
    letter_list list = { letters, capacity, 0 };
    fz_var(text);
    fz_try(ctx)
    {
        const fz_stext_block *block;
        const fz_stext_line *line;
        const fz_stext_char *letter;
        text = read_text(document, page);
        for (block = text->first_block; block; block = block->next)
        {
            if (block->type != FZ_STEXT_BLOCK_TEXT)
                continue;
            for (line = block->u.t.first_line; line; line = line->next)
            {
                for (letter = line->first_char; letter; letter = letter->next)
                    add_letter(&list, letter->c, fz_rect_from_quad(letter->quad));
                add_letter(&list, line->next ? PGL_LINE_END : PGL_PARAGRAPH_END, fz_make_rect(0, 0, 0, 0));
            }
        }
        *count = list.count;
    }
    fz_always(ctx)
        fz_drop_stext_page(ctx, text);
    fz_catch(ctx)
        return document->cookie.abort ? PGL_CANCELLED : pgl_caught(ctx);
    return document->cookie.abort ? PGL_CANCELLED : PGL_OK;
}

static void append_link(fz_context *ctx, pdf_document *pdf, fz_buffer *text, const fz_link *link)
{
    int page = -1;
    float x = 0, y = 0;
    const char *c;
    if (!link->uri)
        return;
    if (!fz_is_external_link(ctx, link->uri))
    {
        fz_link_dest target = pdf_resolve_link_dest(ctx, pdf, link->uri);
        if (target.loc.page < 0)
            return;
        page = target.loc.page;
        x = isfinite(target.x) ? target.x : 0;
        y = isfinite(target.y) ? target.y : 0;
    }

    fz_append_printf(ctx, text, "%g %g %g %g %d %g %g ", link->rect.x0, link->rect.y0, link->rect.x1, link->rect.y1, page, x, y);
    for (c = link->uri; *c && page < 0; c++)
    {
        if ((unsigned char)*c >= ' ') // a line break would let the file make up further links
            fz_append_byte(ctx, text, *c);
    }
    fz_append_byte(ctx, text, '\n');
}

pgl_status pgl_page_links(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_link *links = NULL;
    fz_buffer *text = NULL;
    fz_var(loaded);
    fz_var(links);
    fz_var(text);
    fz_try(ctx)
    {
        const fz_link *link;
        text = fz_new_buffer(ctx, 256);
        loaded = pdf_load_page(ctx, document->pdf, page);
        links = pdf_load_links(ctx, loaded);
        for (link = links; link; link = link->next)
        {
            fz_try(ctx)
                append_link(ctx, document->pdf, text, link);
            fz_catch(ctx)
                fz_ignore_error(ctx); // one broken link must not take the others with it
        }
        pgl_copy_out(ctx, text, buffer, capacity, needed);
    }
    fz_always(ctx)
    {
        fz_drop_buffer(ctx, text);
        fz_drop_link(ctx, links);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}