import { MailAccountPage } from './features/settings/mail-account/mail-account-page';
import { mailAccountPageOfRoot } from './app.config';

describe('the application\'s root', () => {
  it('answers a feature that asks for the page of a person\'s own mail with the page of Settings, Mail, which is the one page of both menus', async () => {
    expect(await mailAccountPageOfRoot()).toBe(MailAccountPage);
  });
});
