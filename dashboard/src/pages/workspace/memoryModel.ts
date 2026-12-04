import type { MemoryDto, MemorySaveRequestDto, MemoryScope, MemoryUpdateRequest } from '../../api';

/** The memory form's state. */
export interface MemoryForm {
  name: string;
  scope: MemoryScope;
  description: string;
  content: string;
}

/** A form for a new memory, or a copy of an existing one (`-copy` added to the name). */
export function memoryForm(source: MemoryDto | null, copy: boolean): MemoryForm {
  if (!source) return { name: '', scope: 'project', description: '', content: '' };
  return {
    name: copy ? source.name + '-copy' : source.name,
    scope: source.scope as MemoryScope,
    description: source.description,
    content: source.content,
  };
}

/** The first problem with the form as a catalog key, or null. A memory needs a name and some text. */
export function validateMemory(form: MemoryForm): { field: 'name' | 'content'; key: string } | null {
  if (!form.name.trim()) return { field: 'name', key: 'errors.detail.Required' };
  if (!form.content.trim() && !form.description.trim()) return { field: 'content', key: 'memory.contentRequired' };
  return null;
}

/** Body of `POST /memories`. Blank description lets the server derive it from the content. */
export function createBody(form: MemoryForm): MemorySaveRequestDto {
  return {
    name: form.name.trim(),
    scope: form.scope,
    description: form.description.trim() || null,
    content: form.content.trim() ? form.content : null,
  };
}

/** Body of `PUT /memories/{id}`. */
export function updateBody(form: MemoryForm): MemoryUpdateRequest {
  return { description: form.description.trim() || null, content: form.content };
}
