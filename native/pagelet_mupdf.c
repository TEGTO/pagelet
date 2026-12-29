#include "internal.h"

#include <string.h>

// Fonts, images and other decoded resources MuPDF may keep per document.
#define STORE_LIMIT ((size_t)32 << 20)

static __declspec(thread) char last_error[256];

const char *pgl_last_error(void)
{
    return last_error;
}

pgl_status pgl_fail(const char *message)
{
    strncpy_s(last_error, sizeof last_error, message, _TRUNCATE);
    return PGL_ERROR;
}

pgl_status pgl_caught(fz_context *ctx)
{
    return pgl_fail(fz_caught_message(ctx));
}

// MuPDF prints to stderr by default, which a windowed app doesn't have.
static void ignore_message(void *user, const char *message)
{
    (void)user, (void)message;
}

pgl_status pgl_open(const wchar_t *path, const char *password, pgl_document **document)
{
    pgl_document *opened;
    fz_stream *file = NULL;
    pgl_status status = PGL_OK;
    fz_context *ctx = fz_new_context(NULL, NULL, STORE_LIMIT);

    *document = NULL;
    if (!ctx)
        return pgl_fail("out of memory");

    fz_set_warning_callback(ctx, ignore_message, NULL);
    fz_set_error_callback(ctx, ignore_message, NULL);
    pgl_install_system_fonts(ctx);

    opened = fz_calloc_no_throw(ctx, 1, sizeof *opened);
    if (!opened)
    {
        fz_drop_context(ctx);
        return pgl_fail("out of memory");
    }

    opened->ctx = ctx;
    fz_var(file);
    fz_try(ctx)
    {
        file = pgl_open_shared_file(ctx, path);
        opened->pdf = pdf_open_document_with_stream(ctx, file);
        if (pdf_needs_password(ctx, opened->pdf) && !(password && pdf_authenticate_password(ctx, opened->pdf, password)))
            status = PGL_PASSWORD_NEEDED;
    }
    fz_always(ctx)
        fz_drop_stream(ctx, file);
    fz_catch(ctx)
        status = pgl_caught(ctx);

    if (status != PGL_OK)
    {
        pgl_close(opened);
        return status;
    }

    *document = opened;
    return PGL_OK;
}

void pgl_close(pgl_document *document)
{
    fz_context *ctx;
    if (!document)
        return;

    ctx = document->ctx;
    pgl_forget_pages(document);
    pdf_drop_document(ctx, document->pdf);
    fz_free(ctx, document);
    fz_drop_context(ctx);
}

pgl_status pgl_info(pgl_document *document, int *page_count, int *flags)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        *page_count = pdf_count_pages(ctx, document->pdf);
        *flags = (pdf_was_repaired(ctx, document->pdf) ? PGL_REPAIRED : 0)
            | (pdf_has_permission(ctx, document->pdf, FZ_PERMISSION_ANNOTATE) ? PGL_CAN_ANNOTATE : 0)
            | (pdf_can_be_saved_incrementally(ctx, document->pdf) ? PGL_CAN_INCREMENTAL : 0)
            | (pdf_dict_getp(ctx, pdf_trailer(ctx, document->pdf), "Root/PageLabels") ? PGL_HAS_LABELS : 0);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_page_sizes(pgl_document *document, int first, int count, float *sizes)
{
    fz_context *ctx = document->ctx;
    int i;
    for (i = 0; i < count; i++)
    {
        fz_rect box = fz_make_rect(0, 0, 612, 792); // a broken page keeps its place as a letter-sized sheet
        fz_try(ctx)
        {
            // Reads two dictionary entries; loading the page would also parse its annotations and resources.
            fz_matrix transform;
            fz_rect bounds;
            pdf_page_obj_transform_box(ctx, pdf_lookup_page_obj(ctx, document->pdf, first + i), &bounds, &transform, FZ_CROP_BOX);
            box = fz_transform_rect(bounds, transform);
        }
        fz_catch(ctx)
            fz_ignore_error(ctx);
        sizes[i * 2] = box.x1 - box.x0;
        sizes[i * 2 + 1] = box.y1 - box.y0;
    }
    return PGL_OK;
}

static void copy_out(fz_context *ctx, fz_buffer *text, char *buffer, size_t capacity, size_t *needed)
{
    const char *content = fz_string_from_buffer(ctx, text);
    *needed = strlen(content) + 1;
    if (*needed <= capacity)
        memcpy(buffer, content, *needed);
}

pgl_status pgl_page_label(pgl_document *document, int page, char *buffer, size_t capacity)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
        pdf_page_label(ctx, document->pdf, page, buffer, capacity);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_page_text(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_buffer *text = NULL;
    fz_var(loaded);
    fz_var(text);
    fz_try(ctx)
    {
        loaded = pdf_load_page(ctx, document->pdf, page);
        text = fz_new_buffer_from_page(ctx, &loaded->super, NULL);
        copy_out(ctx, text, buffer, capacity, needed);
    }
    fz_always(ctx)
    {
        fz_drop_buffer(ctx, text);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

typedef struct
{
    enum pdf_annot_type type;
    float x0, y0, x1, y1;
    const char *text;
} annotation;

static void fill_annotation(fz_context *ctx, pdf_annot *annot, const annotation *values)
{
    static const float yellow[] = { 1, 0.85f, 0.2f };
    static const float red[] = { 1, 0.23f, 0.19f };
    fz_rect box = fz_make_rect(values->x0, values->y0, values->x1, values->y1);

    switch (values->type)
    {
    case PDF_ANNOT_TEXT:
        pdf_set_annot_rect(ctx, annot, fz_make_rect(values->x0, values->y0, values->x0 + 20, values->y0 + 20));
        pdf_set_annot_color(ctx, annot, 3, yellow);
        break;
    case PDF_ANNOT_FREE_TEXT:
        pdf_set_annot_rect(ctx, annot, box);
        pdf_set_annot_default_appearance(ctx, annot, "Helv", 12, 3, red);
        break;
    case PDF_ANNOT_LINE:
        pdf_set_annot_line(ctx, annot, fz_make_point(values->x0, values->y0), fz_make_point(values->x1, values->y1));
        pdf_set_annot_line_end_style(ctx, annot, PDF_ANNOT_LE_CLOSED_ARROW);
        pdf_set_annot_border_width(ctx, annot, 2);
        pdf_set_annot_color(ctx, annot, 3, red);
        pdf_set_annot_interior_color(ctx, annot, 3, red);
        break;
    default:
    {
        fz_quad quad = fz_quad_from_rect(box);
        pdf_set_annot_quad_points(ctx, annot, 1, &quad);
        pdf_set_annot_color(ctx, annot, 3, yellow);
        break;
    }
    }

    if (values->text)
        pdf_set_annot_contents(ctx, annot, values->text);
}

static pgl_status add_annotation(pgl_document *document, int page, const annotation *values)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    pdf_annot *annot = NULL;
    fz_var(loaded);
    fz_var(annot);
    fz_try(ctx)
    {
        pgl_forget_pages(document);
        loaded = pdf_load_page(ctx, document->pdf, page);
        annot = pdf_create_annot(ctx, loaded, values->type);
        fill_annotation(ctx, annot, values);
        pdf_update_annot(ctx, annot);
    }
    fz_always(ctx)
    {
        pdf_drop_annot(ctx, annot);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_add_note(pgl_document *document, int page, float x, float y, const char *text)
{
    annotation values = { PDF_ANNOT_TEXT, x, y, x, y, text };
    return add_annotation(document, page, &values);
}

pgl_status pgl_add_text_box(pgl_document *document, int page, float x0, float y0, float x1, float y1, const char *text)
{
    annotation values = { PDF_ANNOT_FREE_TEXT, x0, y0, x1, y1, text };
    return add_annotation(document, page, &values);
}

pgl_status pgl_add_arrow(pgl_document *document, int page, float x0, float y0, float x1, float y1)
{
    annotation values = { PDF_ANNOT_LINE, x0, y0, x1, y1, NULL };
    return add_annotation(document, page, &values);
}

pgl_status pgl_add_highlight(pgl_document *document, int page, float x0, float y0, float x1, float y1)
{
    annotation values = { PDF_ANNOT_HIGHLIGHT, x0, y0, x1, y1, NULL };
    return add_annotation(document, page, &values);
}

pgl_status pgl_annotation_count(pgl_document *document, int page, int *count)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_var(loaded);
    fz_try(ctx)
    {
        pdf_annot *annot;
        *count = 0;
        loaded = pdf_load_page(ctx, document->pdf, page);
        for (annot = pdf_first_annot(ctx, loaded); annot; annot = pdf_next_annot(ctx, annot))
            (*count)++;
    }
    fz_always(ctx)
        pdf_drop_page(ctx, loaded);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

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

static void append_entries(fz_context *ctx, fz_buffer *text, const fz_outline *entry, int level)
{
    for (; entry; entry = entry->next)
    {
        int i;
        for (i = 0; i < level; i++)
            fz_append_byte(ctx, text, '\t');
        fz_append_string(ctx, text, entry->title ? entry->title : "");
        fz_append_byte(ctx, text, '\n');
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
        copy_out(ctx, text, buffer, capacity, needed);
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

pgl_status pgl_append_changes(pgl_document *document, const char *copy_path)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        pdf_write_options options = pdf_default_write_options;
        options.do_incremental = 1;
        options.do_compress = 1;
        options.do_encrypt = PDF_ENCRYPT_KEEP;
        pdf_save_document(ctx, document->pdf, copy_path, &options);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}