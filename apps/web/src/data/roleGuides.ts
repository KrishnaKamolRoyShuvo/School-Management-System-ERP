export interface TourStep {
  titleEn: string;
  titleBn: string;
  bodyEn: string;
  bodyBn: string;
  targetTestId?: string;
}

export interface RolePortalMeta {
  roleCode: string;
  slug: string;
  labelEn: string;
  labelBn: string;
  taglineEn: string;
  taglineBn: string;
  accentClass: string;
  previewImage: string;
  previewCaptionEn: string;
  previewCaptionBn: string;
  guideStepsEn: string[];
  guideStepsBn: string[];
  tourSteps: TourStep[];
}

export const ROLE_PORTALS: RolePortalMeta[] = [
  {
    roleCode: 'GUARDIAN',
    slug: 'guardian',
    labelEn: 'Parent / Guardian',
    labelBn: 'অভিভাবক / পিতামাতা',
    taglineEn: 'Class & exam routines, results, growth chart, attendance & online fee payment.',
    taglineBn: 'সন্তানের রুটিন, ফলাফল, গ্রোথ চার্ট, উপস্থিতি ও অনলাইন ফি পরিশোধ।',
    accentClass: 'border-emerald-300 dark:border-emerald-700',
    previewImage: '/guide/guide-parent.png',
    previewCaptionEn: 'Parent Dashboard: switch children, view Growth Chart & pay fees in 1 click.',
    previewCaptionBn: 'অভিভাবক ড্যাশবোর্ড: সন্তান পরিবর্তন, গ্রোথ চার্ট ও ১ ক্লিকে ফি পরিশোধ।',
    guideStepsEn: [
      'Pick Parent / Guardian and click Fill Demo Credentials (or Sign Up a new profile).',
      'Enter 000000 for the 2FA security code in Demo Mode.',
      'Check Routines, Attendance, Results + Growth Chart, or click Pay Fee Now.',
      'Click Sign Out when done to try another role.'
    ],
    guideStepsBn: [
      'অভিভাবক রোল বেছে ডেমো তথ্য বসান (অথবা নতুন সাইন আপ করুন)।',
      'ডেমো মোডে 2FA কোড হিসেবে 000000 দিন।',
      'রুটিন, উপস্থিতি, ফলাফল + গ্রোথ চার্ট দেখুন এবং Pay Fee Now দিয়ে ফি দিন।',
      'অন্য রোল দেখতে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Welcome to the Parent Portal',
        titleBn: 'অভিভাবক পোর্টালে স্বাগতম',
        bodyEn: 'Here you can track your child’s daily attendance, class & exam routines, published results, and academic growth.',
        bodyBn: 'এখান থেকে সন্তানের উপস্থিতি, ক্লাস ও পরীক্ষার রুটিন, প্রকাশিত ফলাফল এবং অগ্রগতি দেখতে পারবেন।',
      },
      {
        titleEn: 'Pay Fees & Sync Live with Accounts',
        titleBn: 'ফি পরিশোধ ও লাইভ হিসাব সমন্বয়',
        bodyEn: 'Any fee you pay here immediately updates the school’s Accounts ledger inside your private demo workspace.',
        bodyBn: 'এখানে পরিশোধ করা ফি আপনার ডেমো ওয়ার্কস্পেসের হিসাবরক্ষক লেজারে তাৎক্ষণিক যুক্ত হয়।',
      },
      {
        titleEn: 'Need Help Anytime? Use the 2-Minute Guide',
        titleBn: 'যেকোনো সময় সাহায্যের জন্য ২ মিনিটের গাইড দেখুন',
        bodyEn: 'Click the 2-Minute Guide button in the top bar anytime for simple step-by-step instructions for every role.',
        bodyBn: 'প্রতিটি রোলের সহজ নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'STUDENT',
    slug: 'student',
    labelEn: 'Student',
    labelBn: 'শিক্ষার্থী',
    taglineEn: 'My class timetable, exam schedule, marks, GPA growth & school notices.',
    taglineBn: 'নিজের ক্লাস রুটিন, পরীক্ষার সূচি, নম্বর, জিপিএ গ্রোথ ও স্কুল নোটিশ।',
    accentClass: 'border-sky-300 dark:border-sky-700',
    previewImage: '/guide/guide-parent.png',
    previewCaptionEn: 'Student Portal: weekly class routine, exam dates & academic progress chart.',
    previewCaptionBn: 'শিক্ষার্থী পোর্টাল: সাপ্তাহিক ক্লাস রুটিন, পরীক্ষার তারিখ ও অগ্রগতি চার্ট।',
    guideStepsEn: [
      'Select Student on the Role Page and Sign In (or Sign Up).',
      'Enter your 2FA code (or 000000 in Demo Mode).',
      'Browse Class Routine, Exam Routine, Attendance %, and Results & Growth.',
      'Read School Notices and Sign Out when finished.'
    ],
    guideStepsBn: [
      'শিক্ষার্থী রোল বেছে সাইন ইন (অথবা সাইন আপ) করুন।',
      '2FA কোড দিন (ডেমো মোডে 000000)।',
      'ক্লাস রুটিন, পরীক্ষার রুটিন, উপস্থিতি ও ফলাফল দেখুন।',
      'নোটিশ পড়ে কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Your Personal Student Hub',
        titleBn: 'আপনার শিক্ষার্থী ড্যাশবোর্ড',
        bodyEn: 'Check today’s class routine, upcoming exams, attendance percentage, and term results in one place.',
        bodyBn: 'ক্লাস রুটিন, আসন্ন পরীক্ষা, উপস্থিতি এবং পরীক্ষার ফলাফল এক জায়গাতেই দেখুন।',
      },
      {
        titleEn: 'Open the 2-Minute Guide Anytime',
        titleBn: 'যেকোনো সময় ২ মিনিটের গাইড খুলুন',
        bodyEn: 'Finish this tour and use the 2-Minute Guide button in the header whenever you need quick instructions.',
        bodyBn: 'প্রয়োজন হলে উপরের ২ মিনিটের গাইড বাটন থেকে সহজ ধাপগুলো দেখে নিতে পারেন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'TEACHER',
    slug: 'teacher',
    labelEn: 'Teacher',
    labelBn: 'শিক্ষক',
    taglineEn: 'Daily attendance marking, exam mark entry, timetable & assigned sections.',
    taglineBn: 'দৈনিক উপস্থিতি গ্রহণ, পরীক্ষার নম্বর এন্ট্রি, রুটিন ও নির্ধারিত শাখা।',
    accentClass: 'border-indigo-300 dark:border-indigo-700',
    previewImage: '/guide/guide-teacher.png',
    previewCaptionEn: 'Teacher Workspace: today’s attendance summary, assigned sections & timetable.',
    previewCaptionBn: 'শিক্ষক ওয়ার্কস্পেস: আজকের উপস্থিতি, নির্ধারিত শাখা ও ক্লাস রুটিন।',
    guideStepsEn: [
      'Select Teacher, Sign In with demo credentials, and enter 000000 for 2FA.',
      'Check assigned sections, timetable, and today’s attendance summary.',
      'Open Attendance to mark daily roll or Exams & Results to enter marks.',
      'Click Sign Out when done.'
    ],
    guideStepsBn: [
      'শিক্ষক রোলে সাইন ইন করে 000000 দিয়ে 2FA সম্পন্ন করুন।',
      'নির্ধারিত শাখা, ক্লাস রুটিন ও আজকের উপস্থিতি দেখুন।',
      'Attendance-এ হাজিরা নিন এবং Exams-এ নম্বর এন্ট্রি করুন।',
      'কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Teacher Workspace Overview',
        titleBn: 'শিক্ষক ওয়ার্কস্পেস পরিচিতি',
        bodyEn: 'View your teaching schedule, assigned classes, and quick links to Attendance and Exam Mark Entry.',
        bodyBn: 'আপনার ক্লাস রুটিন, নির্ধারিত শাখা এবং উপস্থিতি ও নম্বর এন্ট্রির শর্টকাট এখানে পাবেন।',
      },
      {
        titleEn: '2-Minute Guide in Header',
        titleBn: 'হেডারে ২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime for a quick checklist of all Teacher and Admin features.',
        bodyBn: 'সব কাজের সহজ নির্দেশিকা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'ACCOUNTANT',
    slug: 'accountant',
    labelEn: 'Accounts',
    labelBn: 'হিসাব ও অর্থ',
    taglineEn: 'Fee collection, live parent payments, expense vouchers, cash close & Trial Balance.',
    taglineBn: 'ফি আদায়, অভিভাবকদের পেমেন্ট যাচাই, ব্যয় ভাউচার ও ট্রায়াল ব্যালেন্স।',
    accentClass: 'border-amber-300 dark:border-amber-700',
    previewImage: '/guide/guide-login.png',
    previewCaptionEn: 'One-click Demo Login leads straight to live fee collection and balanced ledgers.',
    previewCaptionBn: '১-ক্লিক ডেমো লগইন থেকে সরাসরি ফি আদায় ও ব্যালেন্সড লেজার।',
    guideStepsEn: [
      'Select Accounts and Sign In with Demo Fill + 000000.',
      'Check Dashboard KPIs — Parent portal payments appear live in Fee Collected.',
      'Use Fees & Billing for counter receipts and Accounting for vouchers & Trial Balance.',
      'Export CSV/PDF from Reports & Charts, then Sign Out.'
    ],
    guideStepsBn: [
      'হিসাব ও অর্থ রোলে ডেমো তথ্য ও 000000 দিয়ে সাইন ইন করুন।',
      'অভিভাবক পোর্টালে পরিশোধ করা ফি সাথে সাথেই ড্যাশবোর্ডে দেখুন।',
      'Fees-এ রশিদ ও Accounting-এ ভাউচার ও ট্রায়াল ব্যালেন্স পরিচালনা করুন।',
      'Reports থেকে এক্সপোর্ট করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Double-Entry School Accounting',
        titleBn: 'ডাবল-এন্ট্রি স্কুল অ্যাকাউন্টিং',
        bodyEn: 'Every fee payment automatically posts balanced Debit/Credit lines. Check Fees, Accounting, and Reports from the sidebar.',
        bodyBn: 'প্রতিটি ফি আদায় স্বয়ংক্রিয়ভাবে ডেবিট/ক্রেডিট লেজারে জমা হয়। সাইডবার থেকে Fees ও Accounting দেখুন।',
      },
      {
        titleEn: '2-Minute Guide Always Available',
        titleBn: '২ মিনিটের গাইড সবসময় সাথে',
        bodyEn: 'Use the 2-Minute Guide button in the top bar for quick help on receipts, vouchers, and cash close.',
        bodyBn: 'রশিদ, ভাউচার ও ক্যাশ ক্লোজ সম্পর্কে দ্রুত জানতে ২ মিনিটের গাইড বাটন ব্যবহার করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'HR_MANAGER',
    slug: 'hr',
    labelEn: 'HR & Payroll',
    labelBn: 'এইচআর ও বেতন',
    taglineEn: 'Employee contracts, leave approvals, payroll runs, incentives & payout PINs.',
    taglineBn: 'কর্মচারী চুক্তি, ছুটি অনুমোদন, মাসিক বেতন, ভাতা ও পে-আউট পিন।',
    accentClass: 'border-rose-300 dark:border-rose-700',
    previewImage: '/guide/guide-roles.png',
    previewCaptionEn: 'Pick HR & Payroll from the 10-Role Selector to manage staff contracts & pay.',
    previewCaptionBn: 'রোল পেজ থেকে এইচআর ও বেতন বেছে নিয়ে কর্মচারী ও বেতন পরিচালনা করুন।',
    guideStepsEn: [
      'Choose HR & Payroll and Sign In with Demo Fill + 000000.',
      'Open HR & Payroll to set employee contracts and leave types.',
      'Approve staff leave requests and run monthly payroll.',
      'Reset locked payout PINs if needed, then Sign Out.'
    ],
    guideStepsBn: [
      'এইচআর ও বেতন রোলে ডেমো তথ্য ও 000000 দিয়ে সাইন ইন করুন।',
      'HR & Payroll খুলে কর্মচারীর চুক্তি ও ছুটির ধরন সেট করুন।',
      'ছুটির আবেদন অনুমোদন করুন এবং মাসিক বেতন প্রস্তুত করুন।',
      'প্রয়োজনে পে-আউট পিন রিসেট করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'HR & Payroll Command Center',
        titleBn: 'এইচআর ও বেতন কেন্দ্র',
        bodyEn: 'Manage staff contracts, leave balances, payroll generation, and PIN-protected disbursements from HR & Payroll.',
        bodyBn: 'কর্মচারী চুক্তি, ছুটি, বেতন এবং পিন-সুরক্ষিত পেমেন্ট এখান থেকেই পরিচালনা করুন।',
      },
      {
        titleEn: 'Check the 2-Minute Guide',
        titleBn: '২ মিনিটের গাইড দেখুন',
        bodyEn: 'Click the 2-Minute Guide button at the top anytime to review HR workflows.',
        bodyBn: 'এইচআর কাজের সহজ ধাপগুলো দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'BRANCH_ADMIN',
    slug: 'branch-admin',
    labelEn: 'Branch Admin',
    labelBn: 'শাখা অ্যাডমিন',
    taglineEn: 'Branch admissions, student lifecycle, academics, attendance & user accounts.',
    taglineBn: 'শাখার ভর্তি, শিক্ষার্থী প্রমোশন/টিসি, একাডেমিক্স ও ইউজার অ্যাকাউন্ট।',
    accentClass: 'border-cyan-300 dark:border-cyan-700',
    previewImage: '/guide/guide-roles.png',
    previewCaptionEn: 'Branch Admins oversee classes, admissions, attendance approvals, and staff.',
    previewCaptionBn: 'শাখা অ্যাডমিন শ্রেণি, ভর্তি, উপস্থিতি অনুমোদন ও স্টাফ পরিচালনা করেন।',
    guideStepsEn: [
      'Sign In under Branch Admin with 000000 2FA.',
      'Manage Classes, Shifts & Sections in Academics & Structure.',
      'Approve admissions, CSV imports, and attendance corrections.',
      'Create branch user accounts in Admin Settings, then Sign Out.'
    ],
    guideStepsBn: [
      'শাখা অ্যাডমিন রোলে 000000 দিয়ে সাইন ইন করুন।',
      'Academics-এ শ্রেণি ও শাখা এবং Admissions-এ ভর্তি পরিচালনা করুন।',
      'CSV ইমপোর্ট ও উপস্থিতি সংশোধন অনুমোদন করুন।',
      'Admin Settings-এ নতুন ইউজার তৈরি করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Branch Operations Dashboard',
        titleBn: 'শাখা পরিচালনা ড্যাশবোর্ড',
        bodyEn: 'You control everything inside your assigned branch: admissions, students, attendance approvals, and staff.',
        bodyBn: 'আপনার নির্ধারিত শাখার ভর্তি, শিক্ষার্থী, উপস্থিতি অনুমোদন এবং ইউজার পরিচালনা এখান থেকেই করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the top bar anytime for quick instructions.',
        bodyBn: 'যেকোনো সময় নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'INSTITUTION_ADMIN',
    slug: 'org-admin',
    labelEn: 'Organization Admin',
    labelBn: 'প্রতিষ্ঠান অ্যাডমিন',
    taglineEn: 'Multi-branch academics, result publishing, finance approvals & consolidated reports.',
    taglineBn: 'বহু-শাখার একাডেমিক্স, ফলাফল প্রকাশ, আর্থিক অনুমোদন ও সমন্বিত রিপোর্ট।',
    accentClass: 'border-violet-300 dark:border-violet-700',
    previewImage: '/guide/guide-roles.png',
    previewCaptionEn: 'Organization Admins coordinate multi-branch results, finances, and reports.',
    previewCaptionBn: 'প্রতিষ্ঠান অ্যাডমিন সব শাখার ফলাফল, হিসাব ও রিপোর্ট পরিচালনা করেন।',
    guideStepsEn: [
      'Sign In under Organization Admin with 000000 2FA.',
      'Switch branches from the top header bar anytime.',
      'Publish verified exam results, notices, and consolidated reports.',
      'Manage users in Admin Settings, then Sign Out.'
    ],
    guideStepsBn: [
      'প্রতিষ্ঠান অ্যাডমিন রোলে 000000 দিয়ে সাইন ইন করুন।',
      'হেডারের ব্রাঞ্চ সিলেক্টর দিয়ে শাখা পরিবর্তন করুন।',
      'ফলাফল প্রকাশ করুন, নোটিশ পাঠান এবং সমন্বিত রিপোর্ট দেখুন।',
      'Admin Settings থেকে ইউজার পরিচালনা করে শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Multi-Branch Organization Control',
        titleBn: 'বহু-শাখা প্রতিষ্ঠান নিয়ন্ত্রণ',
        bodyEn: 'Use the branch selector in the header to inspect KPIs, publish results, and review reports across campuses.',
        bodyBn: 'হেডারের শাখা সিলেক্টর ব্যবহার করে সব ক্যাম্পাসের কেপিআই ও রিপোর্ট দেখুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime to review workflows for all 10 roles.',
        bodyBn: 'সব রোলের কাজের নিয়ম দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'OWNER',
    slug: 'owner',
    labelEn: 'Owner / Founder',
    labelBn: 'প্রতিষ্ঠাতা / মালিক',
    taglineEn: 'Executive KPIs, financial surplus, branch creation, Security Vault & dual approvals.',
    taglineBn: 'নির্বাহী কেপিআই, নিট উদ্বৃত্ত, শাখা তৈরি, সিকিউরিটি ভল্ট ও চূড়ান্ত অনুমোদন।',
    accentClass: 'border-teal-300 dark:border-teal-700',
    previewImage: '/guide/guide-roles.png',
    previewCaptionEn: 'Owner / Founder views live financial surplus, branches, and Security Vault.',
    previewCaptionBn: 'প্রতিষ্ঠাতা / মালিক আর্থিক উদ্বৃত্ত, শাখা ও সিকিউরিটি ভল্ট পর্যবেক্ষণ করেন।',
    guideStepsEn: [
      'Sign In under Owner / Founder with 000000 2FA.',
      'Review live Occupancy, Attendance, Collection, and Net Surplus KPIs.',
      'Add new campuses in Branches or export ledgers in Reports & Charts.',
      'Verify audit chain integrity in Security Vault, then Sign Out.'
    ],
    guideStepsBn: [
      'প্রতিষ্ঠাতা / মালিক রোলে 000000 দিয়ে সাইন ইন করুন।',
      'ড্যাশবোর্ডে শিক্ষার্থী সংখ্যা, উপস্থিতি ও নিট উদ্বৃত্ত দেখুন।',
      'Branches-এ নতুন শাখা এবং Reports-এ আর্থিক এক্সপোর্ট করুন।',
      'Security Vault-এ অডিট লগ যাচাই করে শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Founder & Executive Oversight',
        titleBn: 'প্রতিষ্ঠাতার নির্বাহী ড্যাশবোর্ড',
        bodyEn: 'Monitor real-time institution health, branch expansion, maker-checker approvals, and the tamper-evident Security Vault.',
        bodyBn: 'প্রতিষ্ঠানের আর্থিক অবস্থা, নতুন শাখা এবং সিকিউরিটি ভল্ট এখান থেকে তদারকি করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the top bar whenever you want a quick tour of any role.',
        bodyBn: 'যেকোনো রোলের নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'STAFF',
    slug: 'staff',
    labelEn: 'Staff & Transport',
    labelBn: 'স্টাফ ও পরিবহন',
    taglineEn: 'Bus fleet, drivers, route stops, student assignments & fuel expense vouchers.',
    taglineBn: 'বাস, চালক, রুট ও স্টপেজ, শিক্ষার্থী আসন বরাদ্দ ও জ্বালানি খরচ।',
    accentClass: 'border-orange-300 dark:border-orange-700',
    previewImage: '/guide/guide-login.png',
    previewCaptionEn: 'Staff & Transport manages school buses, drivers, stops, and fuel expenses.',
    previewCaptionBn: 'স্টাফ ও পরিবহন রোলে বাস, চালক, স্টপেজ ও জ্বালানি খরচ পরিচালনা করুন।',
    guideStepsEn: [
      'Select Staff & Transport and Sign In with 000000 2FA.',
      'Open Transport from the sidebar to add buses, drivers, and stops.',
      'Assign students to seats and record fuel or repair expenses.',
      'Check Staff Notices and Sign Out when finished.'
    ],
    guideStepsBn: [
      'স্টাফ ও পরিবহন রোলে 000000 দিয়ে সাইন ইন করুন।',
      'Transport খুলে বাস, চালক ও রুট স্টপেজ যোগ করুন।',
      'শিক্ষার্থীদের আসন বরাদ্দ ও জ্বালানি খরচ এন্ট্রি করুন।',
      'নোটিশ পড়ুন এবং কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Staff & Transport Operations',
        titleBn: 'স্টাফ ও পরিবহন ওয়ার্কস্পেস',
        bodyEn: 'Use Transport in the sidebar to manage vehicles, drivers, routes, and vehicle expenses.',
        bodyBn: 'গাড়ি, চালক, রুট ও খরচ পরিচালনা করতে সাইডবার থেকে Transport ব্যবহার করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the header for a quick summary of all steps.',
        bodyBn: 'সব ধাপের সংক্ষিপ্ত গাইড দেখতে হেডারের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'SUPER_ADMIN',
    slug: 'super-admin',
    labelEn: 'Super Admin (Creator)',
    labelBn: 'সুপার অ্যাডমিন (নির্মাতা)',
    taglineEn: 'No-code 10-role × 115-feature matrix, ECDSA Policy Lock, branches & diagnostics.',
    taglineBn: '১০টি রোলের ১১৫টি ফিচার সুইচ, ইসিডিএসএ পলিসি লক, শাখা ও ডায়াগনস্টিকস।',
    accentClass: 'border-blue-400 dark:border-blue-600',
    previewImage: '/guide/guide-superadmin.png',
    previewCaptionEn: 'Super Admin Configurator: toggle 115 features across 10 roles + ECDSA Lock.',
    previewCaptionBn: 'সুপার অ্যাডমিন কনফিগারেটর: ১০ রোলের ১১৫টি ফিচার সুইচ ও ECDSA লক।',
    guideStepsEn: [
      'Sign In under Super Admin (Creator) with 000000 2FA.',
      'Open Super Admin to view all 10 roles × 115 feature switches.',
      'Flip any feature ON/OFF with zero code (e.g. Parent Results or Pay Fees).',
      'Click Lock & Sign Policy (ECDSA) to lock rules, then Sign Out.'
    ],
    guideStepsBn: [
      'সুপার অ্যাডমিন রোলে 000000 দিয়ে সাইন ইন করুন।',
      'Super Admin খুলে ১০টি রোলের ১১৫টি ফিচার সুইচ দেখুন।',
      'কোড ছাড়াই যেকোনো ফিচার (যেমন ফলাফল বা ফি পেমেন্ট) চালু/বন্ধ করুন।',
      'Lock & Sign Policy (ECDSA) ক্লিক করে লক করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Product Creator Control Plane',
        titleBn: 'প্রোডাক্ট নির্মাতার কন্ট্রোল প্লেন',
        bodyEn: 'From Super Admin you can enable/disable 115 features across all 10 roles and cryptographically lock policies with zero code changes.',
        bodyBn: 'Super Admin থেকে কোড ছাড়াই ১০টি রোলের ১১৫টি ফিচার চালু/বন্ধ ও ইসিডিএসএ লক করতে পারবেন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime to review how every role experiences your configuration.',
        bodyBn: 'প্রতিটি রোলের কাজের ধরন দেখতে হেডারের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
];

export function findRolePortalBySlug(slug?: string): RolePortalMeta | undefined {
  if (!slug) return undefined;
  return ROLE_PORTALS.find((r) => r.slug === slug.toLowerCase());
}

export function findRolePortalByCode(roleCode?: string): RolePortalMeta {
  if (!roleCode) return ROLE_PORTALS[0];
  return (
    ROLE_PORTALS.find((r) => r.roleCode.toUpperCase() === roleCode.toUpperCase()) ?? ROLE_PORTALS[0]
  );
}
