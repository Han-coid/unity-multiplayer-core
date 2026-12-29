const asyncRoutes = [
  {
    redirect: '/permission/role',
    path: '/permission',
    component: 'Layout',
    children: [
      {
        path: 'role',
        component: 'permission/role',
        meta: {
          title: 'Role Permission'
        },
        name: 'RolePermission'
      }
    ],
    meta: {
      icon: 'lock',
      title: 'Permission'
    },
    alwaysShow: true
  }
]

export default asyncRoutes
