#include "internal.h"

typedef struct
{
    fz_buffer *written;
    int64_t start; // of the buffer, as offsets in the PDF count
} appended;

static void append(fz_context *ctx, void *state, const void *data, size_t size)
{
    fz_append_data(ctx, ((appended *)state)->written, data, size);
}

static int64_t tell(fz_context *ctx, void *state)
{
    appended *target = state;
    (void)ctx;
    return target->start + (int64_t)target->written->len;
}

// MuPDF expects one incremental save and then a document opened anew, which would lose the undo steps. So the write is
// an operation that is taken back, and what it notes down outside the objects is restored.
static void write_changes(fz_context *ctx, pdf_document *pdf, fz_buffer *written)
{
    int sections = pdf->num_incremental_sections;
    int64_t size = pdf->file_size, startxref = pdf->startxref;
    appended target = { written, size - pdf->bias - (int64_t)written->len };
    fz_output *out = fz_new_output(ctx, 0, &target, append, NULL, NULL);
    out->tell = tell;
    pdf_begin_operation(ctx, pdf, "Write");
    fz_try(ctx)
    {
        pdf_write_options options = pdf_default_write_options;
        options.do_incremental = 1;
        options.do_compress = 1;
        options.do_encrypt = PDF_ENCRYPT_KEEP;
        options.dont_regenerate_id = 1;
        pdf->file_size = 0; // it would copy that much of the original first
        pdf_write_document(ctx, pdf, out, &options);
        fz_close_output(ctx, out);
    }
    fz_always(ctx)
    {
        pdf->file_size = size;
        pdf->startxref = startxref;
        pdf->num_incremental_sections = sections;
        pdf->xref_base = 0;
        pdf->disallow_new_increments = 0;
        pdf_abandon_operation(ctx, pdf);
        fz_drop_output(ctx, out);
    }
    fz_catch(ctx)
        fz_rethrow(ctx);
}

pgl_status pgl_changes(pgl_document *document, const unsigned char **changes, size_t *size)
{
    fz_context *ctx = document->ctx;
    fz_buffer *all = NULL;
    fz_var(all);
    fz_try(ctx)
    {
        all = fz_new_buffer(ctx, document->opened_with->len + 1024);
        fz_append_buffer(ctx, all, document->opened_with);
        if (pdf_can_undo(ctx, document->pdf))
            write_changes(ctx, document->pdf, all);
        fz_drop_buffer(ctx, document->changes);
        document->changes = fz_keep_buffer(ctx, all);
        *changes = all->data;
        *size = all->len;
    }
    fz_always(ctx)
        fz_drop_buffer(ctx, all);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_write_original(pgl_document *document, const char *path)
{
    fz_context *ctx = document->ctx;
    fz_stream *file = document->pdf->file;
    fz_output *out = NULL;
    fz_buffer *block = NULL;
    fz_var(out);
    fz_var(block);
    fz_try(ctx)
    {
        int64_t left = pgl_original_size(ctx, file);
        block = fz_new_buffer(ctx, 1 << 16);
        out = fz_new_output_with_path(ctx, path, 0);
        fz_seek(ctx, file, 0, SEEK_SET);
        while (left > 0)
        {
            size_t read = fz_read(ctx, file, block->data, (size_t)fz_mini64(left, (int64_t)block->cap));
            if (read == 0)
                fz_throw(ctx, FZ_ERROR_SYSTEM, "the file got shorter");
            fz_write_data(ctx, out, block->data, read);
            left -= (int64_t)read;
        }
        fz_close_output(ctx, out);
    }
    fz_always(ctx)
    {
        fz_drop_output(ctx, out);
        fz_drop_buffer(ctx, block);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_rewrite(pgl_document *document, const char *path)
{
    fz_context *ctx = document->ctx;
    int sections = document->pdf->num_incremental_sections;
    int64_t startxref = document->pdf->startxref;
    fz_try(ctx)
    {
        pdf_write_options options = pdf_default_write_options;
        options.do_compress = 1;
        options.do_encrypt = PDF_ENCRYPT_KEEP;
        pdf_begin_operation(ctx, document->pdf, "Write");
        fz_try(ctx)
            pdf_save_document(ctx, document->pdf, path, &options);
        fz_always(ctx)
        {
            // As in write_changes: a copy must not end the undo steps.
            document->pdf->startxref = startxref;
            document->pdf->num_incremental_sections = sections;
            pdf_abandon_operation(ctx, document->pdf);
        }
        fz_catch(ctx)
            fz_rethrow(ctx);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

static void find_signature(fz_context *ctx, pdf_obj *field, void *found, pdf_obj **unused)
{
    (void)unused;
    if (!*(int *)found && pdf_signature_is_signed(ctx, pdf_get_bound_document(ctx, field), field))
        *(int *)found = 1;
}

pgl_status pgl_is_signed(pgl_document *document, int *is_signed)
{
    fz_context *ctx = document->ctx;
    *is_signed = 0;
    fz_try(ctx)
        pdf_walk_tree(ctx, pdf_dict_getp(ctx, pdf_trailer(ctx, document->pdf), "Root/AcroForm/Fields"), PDF_NAME(Kids), find_signature, NULL, is_signed, NULL, NULL);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}