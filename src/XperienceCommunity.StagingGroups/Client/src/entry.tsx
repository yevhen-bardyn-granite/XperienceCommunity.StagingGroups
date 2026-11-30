export * from './templates/staging-groups/StagingGroupPages';
export * from './templates/staging-groups/StagingGroupName';

import { installStagingTreeMenu } from './templates/staging-groups/stagingTreeMenu';
import { installStagingGroupReminder } from './templates/staging-groups/StagingGroupReminder';

if (document.documentElement.dataset.stagingGroupsCanSync === 'true') {
  installStagingTreeMenu();
}
installStagingGroupReminder();
