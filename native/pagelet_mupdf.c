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

pgl_status pgl_open(const wchar_t *path, const char *password, const unsigned char *changes, size_t changes_size, pgl_document **document)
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
        opened->opened_with = changes_size ? fz_new_buffer_from_copied_data(ctx, changes, changes_size) : fz_new_buffer(ctx, 0);
        file = pgl_open_shared_file(ctx, path, opened->opened_with);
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
    fz_drop_buffer(ctx, document->opened_with);
    fz_drop_buffer(ctx, document->changes);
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

void pgl_copy_out(fz_context *ctx, fz_buffer *text, char *buffer, size_t capacity, size_t *needed)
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

pgl_status pgl_free_pictures(pgl_document *document)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        pgl_forget_pages(document); // they hold on to their pictures
        fz_empty_store(ctx);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}