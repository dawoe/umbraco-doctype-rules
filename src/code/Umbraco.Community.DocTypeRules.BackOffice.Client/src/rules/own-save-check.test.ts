import { describe, expect, it, vi } from 'vitest';
import { OwnSaveCheck } from './own-save-check.js';

const setup = () => {
  const report = vi.fn();
  return { report, check: new OwnSaveCheck(report) };
};

describe('OwnSaveCheck', () => {
  it('takes an event with the id of the workspace as its own', () => {
    const { check, report } = setup();

    expect(check.classify({ _workspaceEventUnique: 'a' }, 'a')).toBe('own');
    expect(report).not.toHaveBeenCalled();
  });

  it('takes an event with another id as foreign', () => {
    const { check, report } = setup();

    expect(check.classify({ _workspaceEventUnique: 'a' }, 'b')).toBe('foreign');
    expect(report).not.toHaveBeenCalled();
  });

  it('never takes an event without an id as its own', () => {
    const { check, report } = setup();

    expect(check.classify({ _workspaceEventUnique: 'a' }, undefined)).toBe('foreign');
    expect(report).not.toHaveBeenCalled();
  });

  it.each([
    ['is absent', {}],
    ['is undefined', { _workspaceEventUnique: undefined }],
    ['is empty', { _workspaceEventUnique: '' }],
    ['is not a string', { _workspaceEventUnique: 7 }],
  ])('recognises nothing when the field %s, and reports that once', (_case, workspace: { _workspaceEventUnique?: unknown }) => {
    const { check, report } = setup();

    expect(check.classify(workspace, 'a')).toBe('unknown');
    expect(check.classify(workspace, undefined)).toBe('unknown');
    expect(check.classify(workspace, '')).toBe('unknown');
    expect(check.classify(workspace, workspace._workspaceEventUnique as never)).toBe('unknown');

    expect(report).toHaveBeenCalledTimes(1);
    expect(report.mock.calls[0][0]).toContain('Umbraco.Community.DocTypeRules');
    expect(report.mock.calls[0][0]).toContain('_workspaceEventUnique');
    expect(report.mock.calls[0][0]).toContain('not saved');
  });
});
