#include "internal.h"

#include <math.h>
#include <string.h>

// Leaves the iterator on the top-level entry with this title, or past the last entry when there is none.
static int find_entry(fz_context *ctx, fz_outline_iterator *entries, const char *title)
{
    fz_outline_item *item;
    while ((item = fz_outline_iterator_item(ctx, entries)) != NULL)
    {
        if (item->title && strcmp(item->title, title) == 0)
            return 1;
        if (fz_outline_iterator_next(ctx, entries) != 0)
            break;
    }
    return 0;
}

// The same entry as an object: the iterator doesn't give out numbers.
static pdf_obj *find_group(fz_context *ctx, pdf_document *pdf, const char *title)
{
    pdf_obj *entry = pdf_dict_getp(ctx, pdf_trailer(ctx, pdf), "Root/Outlines/First");
    while (entry && strcmp(pdf_dict_get_text_string(ctx, entry, PDF_NAME(Title)), title) != 0)
        entry = pdf_dict_get(ctx, entry, PDF_NAME(Next));
    return entry;
}

pgl_status pgl_add_bookmark(pgl_document *document, const char *group, const char *title, int page, float y)
{
    fz_context *ctx = document->ctx;
    fz_outline_iterator *entries = NULL;
    char *uri = NULL;
    fz_var(entries);
    fz_var(uri);
    fz_try(ctx)
    {
        fz_outline_item item = { 0 };
        fz_link_dest target = fz_make_link_dest_xyz(0, page, 0, y, 0);
        uri = pdf_new_uri_from_explicit_dest(ctx, target);

        entries = pdf_new_outline_iterator(ctx, document->pdf);
        if (!find_entry(ctx, entries, group))
        {
            item.title = (char *)group;
            fz_outline_iterator_insert(ctx, entries, &item);
            fz_outline_iterator_prev(ctx, entries); // insert leaves the position after the new entry
        }

        fz_outline_iterator_down(ctx, entries);
        while (fz_outline_iterator_item(ctx, entries) && fz_outline_iterator_next(ctx, entries) == 0)
        {
        }

        item.title = (char *)title;
        item.uri = uri;
        fz_outline_iterator_insert(ctx, entries, &item);
    }
    fz_always(ctx)
    {
        fz_drop_outline_iterator(ctx, entries);
        fz_free(ctx, uri);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_bookmarks(pgl_document *document, const char *group, char *buffer, size_t capacity, size_t *needed)
{
    fz_context *ctx = document->ctx;
    fz_outline_iterator *entries = NULL;
    fz_buffer *text = NULL;
    fz_var(entries);
    fz_var(text);
    fz_try(ctx)
    {
        text = fz_new_buffer(ctx, 256);
        entries = pdf_new_outline_iterator(ctx, document->pdf); // refuses a tree with cycles
        if (find_entry(ctx, entries, group))
        {
            pdf_obj *entry = pdf_dict_get(ctx, find_group(ctx, document->pdf, group), PDF_NAME(First));
            fz_outline_item *item;
            fz_outline_iterator_down(ctx, entries);
            for (; entry && (item = fz_outline_iterator_item(ctx, entries)) != NULL; entry = pdf_dict_get(ctx, entry, PDF_NAME(Next)))
            {
                fz_link_dest target = item->uri && !fz_is_external_link(ctx, item->uri) ? pdf_resolve_link_dest(ctx, document->pdf, item->uri) : fz_make_link_dest_none();
                fz_append_printf(ctx, text, "%d %d %g ", pdf_to_num(ctx, entry), target.loc.page, isfinite(target.y) ? target.y : 0);
                pgl_append_line(ctx, text, item->title);
                if (fz_outline_iterator_next(ctx, entries) != 0)
                    break;
            }
        }
        pgl_copy_out(ctx, text, buffer, capacity, needed);
    }
    fz_always(ctx)
    {
        fz_drop_outline_iterator(ctx, entries);
        fz_drop_buffer(ctx, text);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

static pdf_obj *find_bookmark(fz_context *ctx, pdf_document *pdf, const char *group, int id)
{
    pdf_obj *entry = pdf_dict_get(ctx, find_group(ctx, pdf, group), PDF_NAME(First));
    while (entry && pdf_to_num(ctx, entry) != id)
        entry = pdf_dict_get(ctx, entry, PDF_NAME(Next));
    if (!entry)
        fz_throw(ctx, FZ_ERROR_ARGUMENT, "the bookmark is gone");
    return entry;
}

pgl_status pgl_rename_bookmark(pgl_document *document, const char *group, int id, const char *title)
{
    fz_context *ctx = document->ctx;
    fz_outline_iterator *entries = NULL;
    fz_var(entries);
    fz_try(ctx)
    {
        entries = pdf_new_outline_iterator(ctx, document->pdf);
        pdf_dict_put_text_string(ctx, find_bookmark(ctx, document->pdf, group, id), PDF_NAME(Title), title);
    }
    fz_always(ctx)
        fz_drop_outline_iterator(ctx, entries);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_delete_bookmark(pgl_document *document, const char *group, int id)
{
    fz_context *ctx = document->ctx;
    fz_outline_iterator *entries = NULL;
    fz_var(entries);
    fz_try(ctx)
    {
        pdf_obj *entry;
        entries = pdf_new_outline_iterator(ctx, document->pdf);
        find_bookmark(ctx, document->pdf, group, id);
        find_entry(ctx, entries, group);
        entry = pdf_dict_get(ctx, find_group(ctx, document->pdf, group), PDF_NAME(First));
        // The last bookmark takes the group with it.
        if (pdf_dict_get(ctx, entry, PDF_NAME(Next)))
        {
            fz_outline_iterator_down(ctx, entries);
            for (; pdf_to_num(ctx, entry) != id; entry = pdf_dict_get(ctx, entry, PDF_NAME(Next)))
                fz_outline_iterator_next(ctx, entries);
        }
        fz_outline_iterator_delete(ctx, entries);
    }
    fz_always(ctx)
        fz_drop_outline_iterator(ctx, entries);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

void pgl_append_line(fz_context *ctx, fz_buffer *text, const char *line)
{
    for (; line && *line; line++)
        fz_append_byte(ctx, text, (unsigned char)*line >= ' ' ? *line : ' '); // a line break would let the file make up further entries
    fz_append_byte(ctx, text, '\n');
}

static void append_entries(fz_context *ctx, fz_buffer *text, const fz_outline *entry, int level)
{
    for (; entry; entry = entry->next)
    {
        int page = entry->uri && !fz_is_external_link(ctx, entry->uri) ? entry->page.page : -1;
        fz_append_printf(ctx, text, "%d %d %d %g %g ", level, entry->is_open, page, isfinite(entry->x) ? entry->x : 0, isfinite(entry->y) ? entry->y : 0);
        pgl_append_line(ctx, text, entry->title);
        append_entries(ctx, text, entry->down, level + 1);
    }
}

pgl_status pgl_contents(pgl_document *document, char *buffer, size_t capacity, size_t *needed)
{
    fz_context *ctx = document->ctx;
    fz_outline *outline = NULL;
    fz_buffer *text = NULL;
    fz_var(outline);
    fz_var(text);
    fz_try(ctx)
    {
        text = fz_new_buffer(ctx, 256);
        outline = pdf_load_outline(ctx, document->pdf);
        append_entries(ctx, text, outline, 0);
        pgl_copy_out(ctx, text, buffer, capacity, needed);
    }
    fz_always(ctx)
    {
        fz_drop_outline(ctx, outline);
        fz_drop_buffer(ctx, text);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}