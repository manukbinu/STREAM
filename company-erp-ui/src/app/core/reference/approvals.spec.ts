import { LOCAL_MANUFACTURE, approvalName } from './approvals';

describe('approvalName', () => {
  it('is the label of the manufacturer, as the server wrote it', () => {
    expect(approvalName({ manufacturer: '29010420 · NORTHWIND CONTROLS CORP.' })).toBe('29010420 · NORTHWIND CONTROLS CORP.');
  });

  it('is local manufacture when there is no manufacturer', () => {
    expect(approvalName({ manufacturer: null })).toBe(LOCAL_MANUFACTURE);
    expect(LOCAL_MANUFACTURE).toBe('Local manufacture');
  });
});
