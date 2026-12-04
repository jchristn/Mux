import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, sessionsApi, type SessionSummaryDto } from '../../api';
import { TextAreaField, TextField } from '../../components/Fields';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { formatTags, metadataPatch, parseLabels, parseTags, renameBody } from './sessionModel';

/**
 * Rename a session and edit its labels and tags. The title is part of the record, so a rename replaces the session
 * (`PUT /sessions/{id}` with its messages); labels and tags go through `PUT /sessions/{id}/metadata`.
 */
export function SessionEditModal({
  session,
  onClose,
  onSaved,
}: {
  session: SessionSummaryDto;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [title, setTitle] = useState(session.title);
  const [labels, setLabels] = useState((session.labels ?? []).join(', '));
  const [tags, setTags] = useState(formatTags(session.tags));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const parsedTags = parseTags(tags);
  const titleMissing = touched && !title.trim();
  const tagsInvalid = touched && parsedTags.invalid.length > 0;

  const submit = async () => {
    setTouched(true);
    if (!title.trim() || parsedTags.invalid.length) return;
    setBusy(true);
    setError(null);
    try {
      if (title.trim() !== session.title) {
        const detail = await sessionsApi.get(api, session.id);
        await sessionsApi.replace(api, session.id, renameBody(detail, title));
      }
      const patch = metadataPatch(session, parseLabels(labels), parsedTags.tags);
      if (patch) await sessionsApi.metadata(api, session.id, patch);
      toast.success(t('common.saved'));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="session-edit"
      title={t('sessions.editTitle')}
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={submit}
    >
      <TextField
        id="session-title"
        label={t('sessions.colTitle')}
        value={title}
        onChange={setTitle}
        error={titleMissing ? t('errors.detail.Required') : null}
        autoFocus
      />
      <TextField
        id="session-labels"
        label={t('sessions.colLabels')}
        hint={t('sessions.labelsHint')}
        value={labels}
        onChange={setLabels}
      />
      <TextAreaField
        id="session-tags"
        label={t('sessions.tags')}
        hint={t('sessions.tagsHint')}
        value={tags}
        onChange={setTags}
        rows={4}
        mono
        error={tagsInvalid ? t('sessions.tagsInvalid', { lines: parsedTags.invalid.join(', ') }) : null}
      />
    </FormModal>
  );
}
